using SkyCD.SDK.FileFormats.DataLoss;
using SkyCD.SDK.Localization;
using SkyCD.SDK.Database.Catalog;
using SkyCD.SDK.Database.Catalog.Items;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.SDK.FileFormats;
using SkyCD.SDK.FileFormats.Reading;
using SkyCD.SDK.FileFormats.Writing;
using SkyCD.SDK.Plugins;
using SkyCD.Plugin.FileFormat.CompressedTextSkyCD.Exceptions;

using SkyCD.Plugin.FileFormat.LegacySkyCD.Services;
using SkyCD.Plugin.FileFormat.CompressedTextSkyCD.Parsing;

namespace SkyCD.Plugin.FileFormat.CompressedTextSkyCD;

public sealed class LegacyCscdPlugin : IFileReaderCapability, IFileWriterCapability
{
    internal const string LegacyProviderId = "SkyCD.Plugin.Legacy.Scd";
    private readonly IPluginServiceContainer services;

    private TextCatalogService GetTextService() =>
        services.GetService(LegacyTextCatalogService.ServiceKey) is { } instance
            ? new TextCatalogService(instance)
            : throw new LegacyTextCatalogServiceUnavailableException();

    private sealed class TextCatalogService(object instance)
    {
        private readonly dynamic catalog = instance;

        public Task<IReadOnlyList<CatalogItem>> ReadAsync(Stream source, CancellationToken cancellationToken) =>
            (Task<IReadOnlyList<CatalogItem>>)catalog.ReadAsync(source, cancellationToken);

        public Task<IReadOnlyList<(string Path, long? SizeBytes)>> PrepareWriteAsync(
            IAsyncEnumerable<CatalogItem> records, CancellationToken cancellationToken) =>
            (Task<IReadOnlyList<(string Path, long? SizeBytes)>>)catalog.PrepareWriteAsync(records, cancellationToken);

        public Task WriteAsync(Stream destination, IReadOnlyList<(string Path, long? SizeBytes)> entries,
            CancellationToken cancellationToken) =>
            (Task)catalog.WriteAsync(destination, entries, cancellationToken);

        public Task<FileFormatDataLossCollection> AssessDataLossAsync(string formatId, string fileName,
            IAsyncEnumerable<CatalogItem> records, CancellationToken cancellationToken) =>
            (Task<FileFormatDataLossCollection>)catalog.AssessDataLossAsync(formatId, fileName, records,
                cancellationToken);
    }

    public LegacyCscdPlugin(IPluginServiceContainer services, ITranslationService? registry = null)
    {
        this.services = services;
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

    public async Task<FileFormatDataLossCollection> AssessDataLossAsync(string fileName,
        ICatalog catalog, CancellationToken cancellationToken = default)
    {
        var loss = await GetTextService().AssessDataLossAsync(SupportedFormat.FormatId, fileName, catalog.Items.GetAll(cancellationToken), cancellationToken);
        loss.Add(FileFormatDataLossCategories.CatalogMetadata, catalog.Properties.Count);
        return loss;
    }

    public async Task ReadAsync(string sourcePath, ICatalog catalog, CancellationToken cancellationToken = default)
    {
        await catalog.Items.ReplaceAsync(ReadRecordsAsync(sourcePath, cancellationToken), cancellationToken);
    }

    private async IAsyncEnumerable<CatalogItem> ReadRecordsAsync(string sourcePath,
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

    public async Task<long> WriteAsync(string destinationPath, ICatalog catalog,
        CancellationToken cancellationToken = default)
    {
        var records = catalog.Items.GetAll(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var text = GetTextService();
        var entries = await text.PrepareWriteAsync(records, cancellationToken);

        await using var destination = new FileStream(destinationPath, FileMode.CreateNew, FileAccess.Write,
            FileShare.None, bufferSize: 4096, useAsync: true);
        await using (var compressed = new DeflateStream(destination, CompressionMode.Compress, leaveOpen: true))
        {
            await text.WriteAsync(compressed, entries, cancellationToken);
        }

        await destination.FlushAsync(cancellationToken);
        return destination.Length;
    }
}
