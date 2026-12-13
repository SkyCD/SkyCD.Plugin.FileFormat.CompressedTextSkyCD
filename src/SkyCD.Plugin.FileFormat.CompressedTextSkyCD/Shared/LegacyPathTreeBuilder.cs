using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using SkyCD.SDK.Capabilities.Catalog;

namespace SkyCD.Plugin.FileFormat.LegacySkyCD.Parsing;

internal static class LegacyPathTreeBuilder
{
    internal static IReadOnlyList<CatalogRecord> Build(IEnumerable<(string Path, long? SizeBytes, bool IsDirectory)> paths,
        CancellationToken cancellationToken)
    {
        var records = new Dictionary<string, CatalogRecord>(StringComparer.Ordinal);
        foreach (var entry in paths.OrderBy(entry => IsHttps(entry.Path, out _) ? 0 : 1)
                     .ThenBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = entry.Path.Trim();
            if (IsHttps(path, out var uri))
            {
                var domainId = Id("library", uri!.Host, ignoreCase: true);
                records.TryAdd(domainId, new CatalogRecord(domainId, uri.Host, CatalogRecordKind.NetworkFolder));
                var resourceId = Id(domainId, uri.AbsoluteUri, ignoreCase: false);
                records.TryAdd(resourceId, new CatalogRecord(resourceId, path, CatalogRecordKind.NetworkResource)
                {
                    ParentId = domainId,
                    Path = path,
                    Size = entry.SizeBytes.GetValueOrDefault()
                });
                continue;
            }

            var parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            var parentId = "library";
            for (var index = 0; index < parts.Length; index++)
            {
                var name = parts[index];
                var id = Id(parentId, name, ignoreCase: false);
                if (!records.ContainsKey(id))
                {
                    var isLast = index == parts.Length - 1;
                    var media = index == 0 && ((name.Length == 2 && char.IsLetter(name[0]) && name[1] == ':') ||
                        (name.StartsWith('[') && name.EndsWith(']')));
                    var kind = isLast && !entry.IsDirectory ? CatalogRecordKind.File :
                        media ? CatalogRecordKind.Media : CatalogRecordKind.Folder;
                    records[id] = new CatalogRecord(id, name, kind)
                    {
                        ParentId = index == 0 ? null : parentId,
                        Path = isLast ? path : string.Join('\\', parts.Take(index + 1)),
                        Size = isLast && !entry.IsDirectory ? entry.SizeBytes.GetValueOrDefault() : 0
                    };
                }
                parentId = id;
            }
        }
        return records.Values.ToArray();
    }

    private static bool IsHttps(string path, out Uri? uri) =>
        Uri.TryCreate(path, UriKind.Absolute, out uri) && uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);

    private static string Id(string parentId, string name, bool ignoreCase)
    {
        var value = parentId + "/" + (ignoreCase ? name.ToLowerInvariant() : name);
        return "import-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    }
}
