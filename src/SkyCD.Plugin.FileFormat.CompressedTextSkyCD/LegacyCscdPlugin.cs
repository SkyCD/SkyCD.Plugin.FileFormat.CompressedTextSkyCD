using SkyCD.Plugin.FileFormat.CompressedTextSkyCD.Export;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.SDK.Capabilities.FileFormats;
using SkyCD.SDK.Localization;
using SkyCD.SDK.Capabilities.Provisioning;
using SkyCD.Plugin.FileFormat.CompressedTextSkyCD.Exceptions;
using SkyCD.SDK.Capabilities.Catalog;
using SkyCD.Plugin.FileFormat.LegacySkyCD.Services;
using SkyCD.Plugin.FileFormat.CompressedTextSkyCD.Parsing;

namespace SkyCD.Plugin.FileFormat.CompressedTextSkyCD;

public sealed class LegacyCscdPlugin : IFileReader, IFileWriter, IRequiredPluginConsumer
{
    internal const string LegacyProviderId = "SkyCD.Plugin.Legacy.Scd";
    private TextCatalogService? textService;

    string IRequiredPluginConsumer.ProviderId => LegacyProviderId;

    void IRequiredPluginConsumer.InitializeRequiredPlugin(IPluginServiceContainer? provider) =>
        textService = provider?.GetService(LegacyTextCatalogService.ServiceKey) is { } instance
            ? new TextCatalogService(instance)
            : null;

    private TextCatalogService GetTextService() =>
        textService ?? throw new LegacyTextCatalogServiceUnavailableException();

    private sealed class TextCatalogService(object instance)
    {
        private readonly dynamic catalog = instance;

        public Task<IReadOnlyList<CatalogRecord>> ReadAsync(Stream source, CancellationToken cancellationToken) =>
            (Task<IReadOnlyList<CatalogRecord>>)catalog.ReadAsync(source, cancellationToken);

        public Task<IReadOnlyList<(string Path, long? SizeBytes)>> PrepareWriteAsync(
            IAsyncEnumerable<CatalogRecord> records, CancellationToken cancellationToken) =>
            (Task<IReadOnlyList<(string Path, long? SizeBytes)>>)catalog.PrepareWriteAsync(records, cancellationToken);

        public Task WriteAsync(Stream destination, IReadOnlyList<(string Path, long? SizeBytes)> entries,
            CancellationToken cancellationToken) =>
            (Task)catalog.WriteAsync(destination, entries, cancellationToken);

        public Task<IReadOnlyList<FileFormatDataLossItem>> AssessDataLossAsync(string formatId, string fileName,
            IAsyncEnumerable<CatalogRecord> records, CancellationToken cancellationToken) =>
            (Task<IReadOnlyList<FileFormatDataLossItem>>)catalog.AssessDataLossAsync(formatId, fileName, records,
                cancellationToken);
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

    public async Task<FileFormatSizeProjection?> ProjectSizeAsync(string fileName,
        IAsyncEnumerable<CatalogRecord> records, IReadOnlyDictionary<string, object?>? metadata = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var text = GetTextService();
        var entries = await text.PrepareWriteAsync(records, cancellationToken);
        using var output = new CountingWriteStream();
        await WriteCompressedAsync(text, output, entries, cancellationToken);
        return new FileFormatSizeProjection(output.Length, IsExact: true);
    }

    public Task<IReadOnlyList<FileFormatDataLossItem>> AssessDataLossAsync(string fileName,
        IAsyncEnumerable<CatalogRecord> records, CancellationToken cancellationToken = default) =>
        GetTextService().AssessDataLossAsync(SupportedFormat.FormatId, fileName, records, cancellationToken);

    public FileReadResult ReadAsync(string sourcePath, CancellationToken cancellationToken = default) =>
        new(ReadRecordsAsync(sourcePath, cancellationToken), ReadOnlyDictionary<string, object?>.Empty);

    private async IAsyncEnumerable<CatalogRecord> ReadRecordsAsync(string sourcePath,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var text = GetTextService();
        await using var source = File.OpenRead(sourcePath);
        using var compressed = new DeflateStream(new CscdCompressedInput(source), CompressionMode.Decompress);
        foreach (var record in await text.ReadAsync(compressed, cancellationToken))
        {
            yield return record;
        }
    }

    public async Task<long> WriteAsync(string destinationPath, IAsyncEnumerable<CatalogRecord> records,
        IReadOnlyDictionary<string, object?>? metadata = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var text = GetTextService();
        var entries = await text.PrepareWriteAsync(records, cancellationToken);

        await using var destination = new FileStream(destinationPath, FileMode.CreateNew, FileAccess.Write,
            FileShare.None, bufferSize: 4096, useAsync: true);
        await WriteCompressedAsync(text, destination, entries, cancellationToken);
        await destination.FlushAsync(cancellationToken);
        return destination.Length;
    }

    private static async Task WriteCompressedAsync(TextCatalogService text, Stream destination,
        IReadOnlyList<(string Path, long? SizeBytes)> entries, CancellationToken cancellationToken)
    {
        await using var compressed = new DeflateStream(destination, CompressionMode.Compress, leaveOpen: true);
        await text.WriteAsync(compressed, entries, cancellationToken);
    }
}
