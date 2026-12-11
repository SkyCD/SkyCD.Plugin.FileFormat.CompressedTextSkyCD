using SkyCD.SDK.Properties;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.SDK.Capabilities.Catalog;
using SkyCD.FileFormats;
using SkyCD.Plugin.FileFormat.LegacySkyCD.Models;
using SkyCD.SDK.Capabilities.FileFormats;

namespace SkyCD.Plugin.FileFormat.LegacySkyCD.Parsing;

internal static class LegacyTextDataLoss
{
    internal static async Task<FileFormatDataLossRequest> BuildRequestAsync(string formatId, string fileName,
        IAsyncEnumerable<CatalogRecord> records,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var entries = new List<FileFormatDataLossEntry>();
        var omittedSyntheticRoot = false;
        await foreach (var record in records.WithCancellation(cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var omitRoot = !omittedSyntheticRoot && LegacyRowPaths.IsSyntheticRoot(record);
            if (omitRoot)
            {
                omittedSyntheticRoot = true;
                if (record.Size == 0 && record.Status is null && record.UnresolvedStatusName is null &&
                    record.Properties.Count == 0 && record.ContentsState == CatalogRecordContentsState.Known)
                {
                    continue;
                }
            }

            var properties = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var (key, value) in record.Properties)
            {
                if (value is not null && (key != KnownPropertyKeys.FullName ||
                    LegacyRowPaths.GetSourceHttpsPath(value) is null))
                {
                    properties.TryAdd(key, GetPropertyText(value));
                }
            }

            entries.Add(new FileFormatDataLossEntry(record.Id, record.ParentId, record.Name, record.Kind.ToString(),
                record.Size, record.Status, properties)
            { ContentsState = record.ContentsState.ToString() });
        }

        return new FileFormatDataLossRequest(formatId, fileName, entries, [],
            CultureInfo.CurrentUICulture.Name);
    }

    private static string? GetPropertyText(object value)
    {
        if (value is JsonElement { ValueKind: JsonValueKind.String } element)
        {
            try
            {
                return element.GetString();
            }
            catch (InvalidOperationException)
            {
                return element.GetRawText();
            }
        }

        return value.ToString();
    }

    internal static FileFormatDataLossAssessment Assess(
        FileFormatDataLossRequest request, bool preservesMediaKind = false, bool omitCatalogLibraryRoot = false,
        bool textFormat = false)
    {
        var httpsFolders = textFormat && request.Entries.Any(entry =>
            entry.Kind.Equals("NetworkFolder", StringComparison.OrdinalIgnoreCase))
            ? GetHttpsFolders(request.Entries, omitCatalogLibraryRoot)
            : [];
        bool WritesSize(FileFormatDataLossEntry entry) =>
            !LegacyRowPaths.IsDirectoryKind(entry.Kind) || httpsFolders.Contains(entry.Id);

        var fieldLosses = FileFormatDataLossAssessmentBuilder.AssessEntries(request,
            FileFormatEntryFieldSupport.Kind | FileFormatEntryFieldSupport.Size);
        var items = fieldLosses.ToList();
        AddNameLoss(request, items);
        AddLoss(request, items, FileFormatDataLossFields.LegacyNetworkKinds, entry => LegacyRowPaths.IsNetworkKind(entry.Kind));
        AddLoss(request, items, FileFormatDataLossFields.LegacyDirectorySizes,
            entry => entry.Size > 0 && !WritesSize(entry));
        if (!preservesMediaKind)
        {
            var mediaEntries = request.Entries
                .Where(entry => string.Equals(entry.Kind, "Media", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            items.AddRange(FileFormatDataLossAssessmentBuilder.AssessEntries(
                request with { Entries = mediaEntries },
                FileFormatEntryFieldSupport.All & ~FileFormatEntryFieldSupport.Kind));
        }
        var affected = 0;
        string? sample = null;
        foreach (var entry in request.Entries)
        {
            if (entry.Size < 0 || !WritesSize(entry))
            {
                continue;
            }

            var size = LegacyScdSize.Format(entry.Size);
            if (LegacyScdSize.TryParse(size, out var restoredBytes) && restoredBytes == entry.Size)
            {
                continue;
            }

            affected++;
            sample ??= FormattableString.Invariant($"{entry.Name}: {entry.Size} bytes → {size.Trim()}");
        }

        if (affected > 0)
        {
            items.Add(new FileFormatDataLossItem(
                FileFormatDataLossCategories.Entries, FileFormatDataLossFields.SizePrecision, affected, sample));
        }

        return new FileFormatDataLossAssessment(items);
    }

    private static HashSet<string> GetHttpsFolders(
        IReadOnlyList<FileFormatDataLossEntry> entries, bool omitCatalogLibraryRoot)
    {
        var rows = entries.Select(entry => new CatalogRecord(
            entry.Id,
            entry.Name,
            Enum.TryParse<CatalogRecordKind>(entry.Kind, ignoreCase: true, out var kind)
                ? kind
                : CatalogRecordKind.File)
        {
            ParentId = entry.ParentId,
            Path = entry.Properties.GetValueOrDefault("Path"),
            Size = entry.Size
        });
        try
        {
            return LegacyRowPaths.Build(rows, omitCatalogLibraryRoot, textFormat: true)
                .Where(row => !row.IsDirectory && LegacyRowPaths.IsDirectoryKind(entries[row.SourceIndex].Kind))
                .Select(row => entries[row.SourceIndex].Id)
                .ToHashSet(StringComparer.Ordinal);
        }
        catch (System.IO.InvalidDataException)
        {
            // The writer already reports an invalid hierarchy.
            return [];
        }
    }

    private static void AddLoss(FileFormatDataLossRequest request, List<FileFormatDataLossItem> items,
        string name, Func<FileFormatDataLossEntry, bool> isAffected)
    {
        var affected = request.Entries.Where(isAffected).ToArray();
        if (affected.Length > 0)
        {
            items.Add(new FileFormatDataLossItem(FileFormatDataLossCategories.Entries, name,
                affected.Length, QuoteName(affected[0].Name)));
        }
    }

    private static void AddNameLoss(FileFormatDataLossRequest request, List<FileFormatDataLossItem> items)
    {
        var formatId = request.FormatId.ToLowerInvariant();
        var affected = 0;
        string? sample = null;
        foreach (var entry in request.Entries)
        {
            if (!LosesName(entry, formatId))
            {
                continue;
            }

            affected++;
            sample ??= QuoteName(entry.Name);
        }

        if (affected > 0)
        {
            items.Add(new FileFormatDataLossItem(FileFormatDataLossCategories.Entries,
                FileFormatDataLossFields.LegacyReservedPathSyntax, affected, sample));
        }
    }

    private static bool LosesName(FileFormatDataLossEntry entry, string formatId)
    {
        var name = entry.Name.AsSpan();
        if ((formatId is "legacy-scd" or "legacy-scd-binary") && name.Contains('\0'))
        {
            // The SCD writers reject these paths instead of attempting a lossy write.
            return false;
        }

        if (name.ContainsAny("/\\") || name.Trim().Length != name.Length)
        {
            return true;
        }

        if (formatId == "legacy-scd-binary")
        {
            // Binary nodes are length-prefixed. A line feed still breaks the size-prefix parser for a file.
            return name.Contains('\n') && entry.Size >= 0 &&
                !LegacyRowPaths.IsDirectoryKind(entry.Kind);
        }

        return name.ContainsAny("\r\n");
    }

    private static string QuoteName(string name) =>
        "\"" + name.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal)
            .Replace("\t", "\\t", StringComparison.Ordinal)
            .Replace("\0", "\\0", StringComparison.Ordinal) + "\"";
}
