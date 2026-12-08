using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using SkyCD.Plugin.FileFormat.LegacySkyCD.Exceptions;
using SkyCD.Plugin.FileFormat.LegacySkyCD.Models;

namespace SkyCD.Plugin.FileFormat.LegacySkyCD.Parsing;

/// <summary>Line grammar shared by the legacy text and compressed-text catalogs.</summary>
internal static class LegacyCatalogLine
{
    private static readonly Regex SizePrefix = new(@"^\[(?<size>[^\]]+)\][ \t]?(?<path>.*)$", RegexOptions.Compiled);

    public static bool IsIgnored(string line) =>
        string.IsNullOrWhiteSpace(line) || IsComment(line);

    private static bool IsComment(string line) =>
        line.AsSpan().TrimStart().StartsWith("#", StringComparison.Ordinal);

    public static void ValidateForWrite(
        IEnumerable<(string Path, long? SizeBytes)> entries,
        CancellationToken cancellationToken,
        bool rejectNullCharacters = false)
    {
        foreach (var (path, sizeBytes) in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (rejectNullCharacters && path.Contains('\0'))
            {
                throw new LegacyNullPathException();
            }
            if (IsComment(path) && IsComment(Format(path, sizeBytes)))
            {
                throw new LegacyCommentPathException(path);
            }
        }
    }

    // Text writers explicitly mark directories with a trailing separator.
    public static LegacyCatalogLineEntry ParseTextRecord(string path) =>
        path.EndsWith('\\')
            ? new LegacyCatalogLineEntry(path, null, true)
            : Parse(path);

    public static LegacyCatalogLineEntry Parse(string path)
        => ParseWithPrefixOffset(path).Entry;

    internal static (LegacyCatalogLineEntry Entry, int? PrefixOffset) ParseWithPrefixOffset(string path)
    {
        var segmentStart = path.LastIndexOf('\\') + 1;
        var sizeMatch = SizePrefix.Match(path[segmentStart..]);
        if (sizeMatch.Success && LegacyScdSize.TryParse(sizeMatch.Groups["size"].Value, out var parsedBytes))
        {
            return (new LegacyCatalogLineEntry(path[..segmentStart] + sizeMatch.Groups["path"].Value.TrimEnd(), parsedBytes,
                false), segmentStart);
        }

        var prefix = SizePrefix.Match(path);
        if (prefix.Success && LegacyScdSize.TryParse(prefix.Groups["size"].Value, out var prefixBytes))
            return (new LegacyCatalogLineEntry(prefix.Groups["path"].Value.TrimEnd(), prefixBytes, false), 0);

        return (new LegacyCatalogLineEntry(path, null, true), null);
    }

    public static string Format(string path, long? sizeBytes)
    {
        if (sizeBytes is not >= 0)
            return path;

        var segmentStart = path.LastIndexOf('\\') + 1;
        return path[..segmentStart] + $"[{LegacyScdSize.Format(sizeBytes.Value)}] " + path[segmentStart..];
    }
}

internal readonly record struct LegacyCatalogLineEntry(string Path, long? SizeBytes, bool IsDirectory);
