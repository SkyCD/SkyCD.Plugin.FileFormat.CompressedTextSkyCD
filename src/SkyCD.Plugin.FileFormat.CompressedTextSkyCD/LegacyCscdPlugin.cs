using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Collections.ObjectModel;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.SDK.Capabilities.FileFormats;
using SkyCD.SDK.Localization;
using SkyCD.SDK.Capabilities.Provisioning;
using SkyCD.Plugin.FileFormat.CompressedTextSkyCD.Exceptions;
using SkyCD.SDK.Capabilities.Catalog;
using SkyCD.Plugin.FileFormat.LegacySkyCD.Services;
using SkyCD.Plugin.FileFormat.LegacySkyCD.Export;
using SkyCD.Plugin.FileFormat.LegacySkyCD.Parsing;
using SkyCD.Plugin.FileFormat.CompressedTextSkyCD.Parsing;

namespace SkyCD.Plugin.FileFormat.CompressedTextSkyCD;

public sealed class LegacyCscdPlugin : IFileReader, IFileWriter, IRequiredPluginConsumer
{
    internal const string LegacyProviderId = "SkyCD.Plugin.Legacy.Scd";
    private CatalogLineService? lineService;

    string IRequiredPluginConsumer.ProviderId => LegacyProviderId;

    void IRequiredPluginConsumer.InitializeRequiredPlugin(IPluginServiceContainer? provider) =>
        lineService = provider?.GetService(LegacyCatalogLineCodec.ServiceKey) is { } instance
            ? new CatalogLineService(instance)
            : null;

    private CatalogLineService GetLineService() =>
        lineService ?? throw new LegacyCatalogLineCodecUnavailableException();

    private sealed class CatalogLineService(object instance)
    {
        private readonly dynamic codec = instance;

        public (string Path, long? SizeBytes, bool IsDirectory)? ParseTextLine(string line) =>
            ((string Path, long? SizeBytes, bool IsDirectory)?)codec.ParseTextLine(line);

        public void ValidateForWrite(IEnumerable<(string Path, long? SizeBytes)> entries,
            CancellationToken cancellationToken) =>
            codec.ValidateForWrite(entries, cancellationToken);

        public string Format(string path, long? sizeBytes) => (string)codec.Format(path, sizeBytes);
    }

    public LegacyCscdPlugin(ITranslationRegistry? registry = null)
    {
        registry?.RegisterCatalog(new EmbeddedTranslationCatalog(typeof(LegacyCscdPlugin).Assembly,
            "SkyCD.Plugin.FileFormat.CompressedTextSkyCD.Translations."));
    }

    public FileFormatDescriptor SupportedFormat =>
        new(
            FormatId: "legacy-cscd",
            DisplayName: "SkyCD Compressed Text Format",
            Extensions: [".cscd"],
            MimeTypes: ["application/vnd.skycd.cscd"],
            CanRead: true,
            CanWrite: true);

    /// <summary>Version of the desktop final-row size projection supported by this writer.</summary>
    public int LegacyFinalSizeProjectionVersion => 1;

    public async Task<IReadOnlyList<FileFormatDataLossItem>> AssessDataLossAsync(string fileName,
        IAsyncEnumerable<CatalogRecord> records,
        CancellationToken cancellationToken = default)
    {
        var request = await LegacyTextDataLoss.BuildRequestAsync(SupportedFormat.FormatId, fileName, records,
            cancellationToken);
        var assessment = LegacyTextDataLoss.Assess(request, textFormat: true);
        return assessment.Items;
    }

    public FileReadResult ReadAsync(string sourcePath, CancellationToken cancellationToken = default) =>
        new(ReadRecordsAsync(sourcePath, cancellationToken), ReadOnlyDictionary<string, object?>.Empty);

    private async IAsyncEnumerable<CatalogRecord> ReadRecordsAsync(string sourcePath,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var lines = GetLineService();
        await using var source = File.OpenRead(sourcePath);
        using var compressed = new DeflateStream(new CscdCompressedInput(source), CompressionMode.Decompress);
        using var reader = new StreamReader(compressed, Encoding.UTF8, leaveOpen: true);
        var paths = new List<(string Path, long? SizeBytes, bool IsDirectory)>();
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (lines.ParseTextLine(line) is { } entry)
            {
                paths.Add(entry);
            }
        }
        foreach (var record in LegacyPathTreeBuilder.Build(paths, cancellationToken))
        {
            yield return record;
        }
    }

    public async Task<long> WriteAsync(string destinationPath, IAsyncEnumerable<CatalogRecord> records,
        IReadOnlyDictionary<string, object?>? metadata = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var lines = GetLineService();
        var rows = await LegacyRowPaths.BuildAsync(records, cancellationToken);
        var entries = rows.Select(entry => (entry.Path, entry.SizeBytes)).ToArray();
        lines.ValidateForWrite(entries, cancellationToken);

        await using var destination = new FileStream(destinationPath, FileMode.CreateNew, FileAccess.Write,
            FileShare.None, bufferSize: 4096, useAsync: true);
        await using (var compressed = new DeflateStream(destination, CompressionMode.Compress, leaveOpen: true))
        {
            await LegacyCatalogWriter.WriteAllAsync(compressed, entries, lines.Format, cancellationToken);
        }

        await destination.FlushAsync(cancellationToken);
        return destination.Length;
    }
}
