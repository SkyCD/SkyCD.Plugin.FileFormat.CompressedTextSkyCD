using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.FileFormats;
using SkyCD.SDK.Capabilities.Catalog;

namespace SkyCD.Plugin.FileFormat.LegacySkyCD.Parsing;

/// <summary>
/// Builds legacy path entries from flat catalog rows, reconstructing the parent chain into
/// backslash-separated paths so path-only legacy formats keep their hierarchy.
/// </summary>
internal static class LegacyRowPaths
{
    public static async Task<List<LegacyRowEntry>> BuildAsync(IAsyncEnumerable<CatalogRecord> records,
        CancellationToken cancellationToken)
    {
        var rows = new List<Dictionary<string, object?>>();
        await foreach (var record in records.WithCancellation(cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = new Dictionary<string, object?>
            {
                ["id"] = record.Id,
                ["parentId"] = record.ParentId,
                ["name"] = record.Name,
                ["path"] = record.Path,
                ["kind"] = record.Kind.ToString(),
                ["size"] = record.Size
            };
            if (record.Id.Length == 0 && record.Name.Length == 0 && record.Path is not null)
            {
                row["fullPath"] = record.Path;
            }

            if (record.Properties.TryGetValue("skycd.legacy_https_path", out var detachedHttpsPath))
            {
                row["legacyHttpsPath"] = detachedHttpsPath;
            }

            rows.Add(row);
        }

        return Build(rows, omitCatalogLibraryRoot: true, textFormat: true);
    }

    public static List<LegacyRowEntry> Build(
        IEnumerable<Dictionary<string, object?>> rows, bool omitCatalogLibraryRoot = false, bool textFormat = false)
    {
        var list = rows.ToList();
        var byId = new Dictionary<string, Dictionary<string, object?>>(System.StringComparer.Ordinal);
        foreach (var row in list)
        {
            var id = ReadString(row, "id");
            if (string.IsNullOrWhiteSpace(id))
            {
                id = ReadString(row, "nodeId");
            }

            if (!string.IsNullOrWhiteSpace(id))
            {
                byId.TryAdd(id, row);
            }
        }

        var paths = new Dictionary<Dictionary<string, object?>, (string Path, bool HasBlankAncestor)>();
        Dictionary<string, object?>? wrapper = null;
        if (omitCatalogLibraryRoot && byId.TryGetValue("library", out var library) &&
            IsCatalogLibraryRoot("library", ReadString(library, "parentId"), ReadString(library, "name"),
                ReadString(library, "kind")))
        {
            // The desktop importer recreates this root when opening any path-based catalog.
            wrapper = library;
            paths[wrapper] = (string.Empty, false);
        }

        (string Path, bool HasBlankAncestor) Resolve(Dictionary<string, object?> row)
        {
            var pending = new Stack<Dictionary<string, object?>>();
            var visited = new HashSet<Dictionary<string, object?>>();
            var current = row;
            while (!paths.ContainsKey(current))
            {
                if (!visited.Add(current))
                {
                    throw new System.IO.InvalidDataException("The legacy catalog cannot represent a cycle in the parent hierarchy.");
                }

                var parentId = ReadString(current, "parentId");
                if (!string.IsNullOrWhiteSpace(parentId) && byId.TryGetValue(parentId, out var parent))
                {
                    pending.Push(current);
                    current = parent;
                    continue;
                }

                var savedPath = ReadString(current, "path").TrimStart('/');
                var name = ReadString(current, "name");
                var hasDetachedHttpsPath = TryGet(current, "legacyHttpsPath", out var detachedPath);
                var detachedHttpsPath = detachedPath?.ToString();
                var isNetwork = IsNetworkRow(current);
                var explicitHttpsPath = LegacyHttpsPaths.Compose(string.Empty, name,
                    allowExplicitUrl: string.IsNullOrWhiteSpace(parentId) || isNetwork);
                if (explicitHttpsPath is not null || !string.IsNullOrEmpty(detachedHttpsPath))
                {
                    paths[current] = (explicitHttpsPath ?? detachedHttpsPath!, false);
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
                    // Untagged saved paths can also describe literal filesystem names.
                    var isHttps = !hasDetachedHttpsPath && textFormat && IsHttpsPath(savedPath);
                    paths[current] = isHttps
                        ? (savedPath, false)
                        : (savedPath.Replace('/', '\\'), savedPath.Split('/')
                            .SkipLast(1).Any(segment => segment.Length > 0 && string.IsNullOrWhiteSpace(segment)));
                }

                break;
            }

            var (resolved, hasBlankAncestor) = paths[current];
            while (pending.TryPop(out var child))
            {
                var name = ReadString(child, "name");
                var httpsPath = LegacyHttpsPaths.Compose(resolved, name, allowExplicitUrl: IsNetworkRow(child));
                hasBlankAncestor = httpsPath is null && (hasBlankAncestor ||
                    (!ReferenceEquals(current, wrapper) && string.IsNullOrWhiteSpace(ReadString(current, "name"))));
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

            var kind = ReadKind(row);

            var isFolder = IsDirectoryKind(kind);
            if (TryGet(row, "fullPath", out var fullPath) && fullPath is string originalPath)
            {
                result.Add(new LegacyRowEntry(originalPath, isFolder ? null : ReadSize(row), isFolder)
                { SourceIndex = index });
                continue;
            }

            var (path, hasBlankAncestor) = Resolve(row);
            var networkUrl = kind.Equals("NetworkFolder", System.StringComparison.OrdinalIgnoreCase) && IsHttpsPath(path);
            var writeAsResource = textFormat && networkUrl;
            if (isFolder && !networkUrl && !path.EndsWith('\\'))
            {
                path += "\\";
            }

            // The desktop imports absolute HTTPS paths as sibling resources beneath their host.
            // Text records can keep their size, but do not encode the URL folder hierarchy.
            long? size = isFolder && !writeAsResource ? null : ReadSize(row);
            result.Add(new LegacyRowEntry(path, size, isFolder && !writeAsResource) { SourceIndex = index, HasBlankAncestor = hasBlankAncestor });
        }

        return result;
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

    private static string ReadKind(Dictionary<string, object?> row)
    {
        var kind = ReadString(row, "kind");
        return string.IsNullOrWhiteSpace(kind) ? ReadString(row, "type") : kind;
    }

    private static string FormatLiteralRootName(string name) =>
        IsHttpsPath(name) ? name.TrimEnd().Replace('/', '\\') : name.TrimEnd();

    private static bool IsNetworkRow(Dictionary<string, object?> row) => IsNetworkKind(ReadKind(row));

    private static long? ReadSize(Dictionary<string, object?> row)
    {
        foreach (var key in new[] { "size", "sizeBytes" })
        {
            if (!TryGet(row, key, out var value) || value is null)
            {
                continue;
            }

            if (long.TryParse(value.ToString(), out var parsed))
            {
                return parsed;
            }
        }

        return null;
    }

    private static string ReadString(Dictionary<string, object?> row, string key) =>
        TryGet(row, key, out var value) ? value?.ToString() ?? string.Empty : string.Empty;

    private static bool TryGet(Dictionary<string, object?> row, string key, out object? value)
    {
        if (row.TryGetValue(key, out value))
        {
            return true;
        }

        foreach (var (candidate, candidateValue) in row)
        {
            if (candidate.Equals(key, System.StringComparison.OrdinalIgnoreCase))
            {
                value = candidateValue;
                return true;
            }
        }

        value = null;
        return false;
    }
}

internal readonly record struct LegacyRowEntry(string Path, long? SizeBytes, bool IsDirectory)
{
    internal int SourceIndex { get; init; }
    internal bool HasBlankAncestor { get; init; }
}
