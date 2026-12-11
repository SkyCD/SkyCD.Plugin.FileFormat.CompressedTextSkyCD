using SkyCD.SDK.Capabilities.Properties;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.FileFormats;
using SkyCD.SDK.Capabilities.Catalog;

namespace SkyCD.Plugin.FileFormat.LegacySkyCD.Parsing;

/// <summary>
/// Builds legacy path entries from SDK catalog records, reconstructing the parent chain into
/// backslash-separated paths so path-only legacy formats keep their hierarchy.
/// </summary>
internal static class LegacyRowPaths
{
    public static async Task<List<LegacyRowEntry>> BuildAsync(IAsyncEnumerable<CatalogRecord> records,
        CancellationToken cancellationToken)
    {
        var rows = new List<CatalogRecord>();
        await foreach (var record in records.WithCancellation(cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            rows.Add(record);
        }

        return Build(rows, omitCatalogLibraryRoot: true, textFormat: true);
    }

    public static List<LegacyRowEntry> Build(
        IEnumerable<CatalogRecord> rows, bool omitCatalogLibraryRoot = false, bool textFormat = false)
    {
        var list = rows.ToList();
        var byId = new Dictionary<string, CatalogRecord>(System.StringComparer.Ordinal);
        foreach (var row in list)
        {
            if (!string.IsNullOrWhiteSpace(row.Id))
            {
                byId.TryAdd(row.Id, row);
            }
        }

        var paths = new Dictionary<CatalogRecord, (string Path, bool HasBlankAncestor)>(ReferenceEqualityComparer.Instance);
        CatalogRecord? wrapper = null;
        if (omitCatalogLibraryRoot && byId.TryGetValue("library", out var library) &&
            IsCatalogLibraryRoot(library.Id, library.ParentId, library.Name, library.Kind.ToString()))
        {
            // The desktop importer recreates this root when opening any path-based catalog.
            wrapper = library;
            paths[wrapper] = (string.Empty, false);
        }

        (string Path, bool HasBlankAncestor) Resolve(CatalogRecord row)
        {
            var pending = new Stack<CatalogRecord>();
            var visited = new HashSet<CatalogRecord>(ReferenceEqualityComparer.Instance);
            var current = row;
            while (!paths.ContainsKey(current))
            {
                if (!visited.Add(current))
                {
                    throw new System.IO.InvalidDataException("The legacy catalog cannot represent a cycle in the parent hierarchy.");
                }

                var parentId = current.ParentId;
                if (!string.IsNullOrWhiteSpace(parentId) && byId.TryGetValue(parentId, out var parent))
                {
                    pending.Push(current);
                    current = parent;
                    continue;
                }

                var savedPath = current.Path?.TrimStart('/') ?? string.Empty;
                var name = current.Name;
                var sourceHttpsPath = GetSourceHttpsPath(current.Properties.GetValueOrDefault(KnownPropertyKeys.FullName));
                var isNetwork = IsNetworkRow(current);
                var explicitHttpsPath = LegacyHttpsPaths.Compose(string.Empty, name,
                    allowExplicitUrl: string.IsNullOrWhiteSpace(parentId) || isNetwork);
                if (explicitHttpsPath is not null || sourceHttpsPath is not null)
                {
                    paths[current] = (explicitHttpsPath ?? sourceHttpsPath!, false);
                }
                else if (string.IsNullOrWhiteSpace(parentId))
                {
                    paths[current] = (name.TrimEnd(), false);
                }
                else if (string.IsNullOrWhiteSpace(savedPath))
                {
                    paths[current] = (FormatLiteralRootName(name), false);
                }
                else
                {
                    paths[current] = (savedPath.Replace('/', '\\'), savedPath.Split('/')
                        .SkipLast(1).Any(segment => segment.Length > 0 && string.IsNullOrWhiteSpace(segment)));
                }

                break;
            }

            var (resolved, hasBlankAncestor) = paths[current];
            while (pending.TryPop(out var child))
            {
                var name = child.Name;
                var httpsPath = LegacyHttpsPaths.Compose(resolved, name, allowExplicitUrl: IsNetworkRow(child));
                hasBlankAncestor = httpsPath is null && (hasBlankAncestor ||
                    (!ReferenceEquals(current, wrapper) && string.IsNullOrWhiteSpace(current.Name)));
                resolved = httpsPath ?? (resolved.Length == 0
                    ? FormatLiteralRootName(name)
                    : resolved.EndsWith('\\') ? resolved + name.TrimEnd() : $"{resolved}\\{name.TrimEnd()}");
                paths[child] = (resolved, hasBlankAncestor);
                current = child;
            }

            return (resolved, hasBlankAncestor);
        }

        var result = new List<LegacyRowEntry>(list.Count);
        for (var index = 0; index < list.Count; index++)
        {
            var row = list[index];
            if (ReferenceEquals(row, wrapper))
            {
                continue;
            }

            var kind = row.Kind;

            var isFolder = kind is CatalogRecordKind.Folder or CatalogRecordKind.Media or CatalogRecordKind.NetworkFolder;
            if (row.Id.Length == 0 && row.Name.Length == 0 && row.Path is { } originalPath)
            {
                result.Add(new LegacyRowEntry(originalPath, isFolder ? null : row.Size, isFolder)
                { SourceIndex = index });
                continue;
            }

            var (path, hasBlankAncestor) = Resolve(row);
            var networkUrl = kind == CatalogRecordKind.NetworkFolder && IsHttpsPath(path);
            var writeAsResource = textFormat && networkUrl;
            if (isFolder && !networkUrl && !path.EndsWith('\\'))
            {
                path += "\\";
            }

            // The desktop imports absolute HTTPS paths as sibling resources beneath their host.
            // Text records can keep their size, but do not encode the URL folder hierarchy.
            long? size = isFolder && !writeAsResource ? null : row.Size;
            result.Add(new LegacyRowEntry(path, size, isFolder && !writeAsResource) { SourceIndex = index, HasBlankAncestor = hasBlankAncestor });
        }

        return result;
    }

    internal static string? GetSourceHttpsPath(object? value)
    {
        var path = value?.ToString();
        return System.Uri.TryCreate(path, System.UriKind.Absolute, out var uri) && uri.Scheme == System.Uri.UriSchemeHttps
            ? path
            : null;
    }

    private static bool IsHttpsPath(string path) =>
        System.Uri.TryCreate(path.Trim(), System.UriKind.Absolute, out var uri) && uri.Scheme == System.Uri.UriSchemeHttps;

    internal static bool IsCatalogLibraryRoot(string id, string? parentId, string name, string kind) =>
        id == "library" && string.IsNullOrEmpty(parentId) && name == "Library" &&
        kind.Equals("folder", System.StringComparison.OrdinalIgnoreCase);

    internal static bool IsDirectoryKind(string kind) =>
        kind.Equals("Folder", System.StringComparison.OrdinalIgnoreCase) ||
        kind.Equals("Media", System.StringComparison.OrdinalIgnoreCase) ||
        kind.Equals("NetworkFolder", System.StringComparison.OrdinalIgnoreCase);

    internal static bool IsNetworkKind(string kind) =>
        kind.Equals("NetworkFolder", System.StringComparison.OrdinalIgnoreCase) ||
        kind.Equals("NetworkResource", System.StringComparison.OrdinalIgnoreCase);

    private static string FormatLiteralRootName(string name) =>
        IsHttpsPath(name) ? name.TrimEnd().Replace('/', '\\') : name.TrimEnd();

    private static bool IsNetworkRow(CatalogRecord row) =>
        row.Kind is CatalogRecordKind.NetworkFolder or CatalogRecordKind.NetworkResource;

}

internal readonly record struct LegacyRowEntry(string Path, long? SizeBytes, bool IsDirectory)
{
    internal int SourceIndex { get; init; }
    internal bool HasBlankAncestor { get; init; }
}
