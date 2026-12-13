using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SkyCD.Plugin.FileFormat.LegacySkyCD.Export;

/// <summary>Writes one formatted legacy catalog line per entry.</summary>
internal static class LegacyCatalogWriter
{
    public static async Task WriteAllAsync(
        Stream target,
        IReadOnlyList<(string Path, long? SizeBytes)> entries,
        Func<string, long?, string> format,
        CancellationToken cancellationToken)
    {
        using var writer = new StreamWriter(target, Encoding.UTF8, leaveOpen: true);
        for (var index = 0; index < entries.Count; index++)
        {
            var (path, sizeBytes) = entries[index];
            await writer.WriteLineAsync(format(path, sizeBytes).AsMemory(),
                cancellationToken);
        }

        await writer.FlushAsync(cancellationToken);
    }
}
