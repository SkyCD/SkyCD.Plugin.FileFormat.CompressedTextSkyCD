using SkyCD.Testing;
using SkyCD.SDK.Models;
using SkyCD.SDK.Properties;
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.SDK.Capabilities.FileFormats;
using SkyCD.SDK.Capabilities.Provisioning;
using SkyCD.Plugin.FileFormat.LegacySkyCD.Services;
using SkyCD.Plugin.FileFormat.CompressedTextSkyCD;
using Xunit;
using SkyCD.SDK.Capabilities.Catalog;

namespace SkyCD.Plugin.FileFormat.CompressedTextSkyCD.Tests;

public class LegacyCscdPluginTests
{
    [Fact]
    public async Task ReadAndWritePreserveEmbeddedNulInPath()
    {
        const string name = "bad\0name.txt";
        var plugin = CreatePlugin();
        using var files = new TestFiles();
        CatalogItem[] records = [new("entry", name, CatalogItemKind.File) { Size = 4 }];

        var bytes = await plugin.WriteAsync(files.Output, new InMemoryCatalogRepository(records));

        Assert.Equal(new FileInfo(files.Output).Length, bytes);
        using var catalog = new InMemoryCatalogRepository();
        await plugin.ReadAsync(files.Output, catalog);
        var items = await catalog.Items.GetAll().ToArrayAsync();
        Assert.Equal(name, Assert.Single(items).Path);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AssessmentReportsFolderHierarchyOnlyWhenTheParentIsMissing(bool omitParent)
    {
        var plugin = CreatePlugin();
        CatalogItem[] records =
        [
            new("folder", "Archive", CatalogItemKind.Folder),
            new("entry", "note.txt", CatalogItemKind.File) { ParentId = omitParent ? "outside" : "folder" }
        ];

        var losses = await plugin.AssessDataLossAsync("selection.cscd", new InMemoryCatalogRepository(records));
        var hierarchy = losses.Where(item => item.Name == FileFormatDataLossFields.ParentId);
        if (omitParent)
        {
            Assert.Equal(1, Assert.Single(hierarchy).AffectedCount);
        }
        else
        {
            Assert.Empty(hierarchy);
        }
    }

    [Fact]
    public async Task ReadAsync_ProducesIndependentRootsAndParentLinks()
    {
        using var files = new TestFiles();
        var source = await files.CompressAsync("Library\\[12 Bytes] x.txt\nLIbrary\\[24 Bytes] x.txt\nhttps://example.test/a\n");

        var records = await ReadRecordsAsync(source);

        var first = Assert.Single(records, item => item.Name == "Library");
        var second = Assert.Single(records, item => item.Name == "LIbrary");
        var host = Assert.Single(records, item => item.Kind == CatalogItemKind.NetworkFolder);
        Assert.Null(first.ParentId);
        Assert.Null(second.ParentId);
        Assert.Null(host.ParentId);
        Assert.Contains(records, item => item.Name == "x.txt" && item.ParentId == first.Id && item.Size == 12);
        Assert.Contains(records, item => item.Name == "x.txt" && item.ParentId == second.Id && item.Size == 24);
        Assert.Contains(records, item => item.Kind == CatalogItemKind.NetworkResource && item.ParentId == host.Id);
        Assert.DoesNotContain(records, item => item.Id == "library");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReadAsync_RejectsIncompleteDeflateStream(bool empty)
    {
        var fixturePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Cscd", "catalog-sample.cscd");
        var compressed = await File.ReadAllBytesAsync(fixturePath);
        using var files = new TestFiles();
        var source = files.WriteSource(compressed[..(empty ? 0 : compressed.Length - 1)]);
        var error = await Assert.ThrowsAnyAsync<IOException>(() => ReadRecordsAsync(source));
        Assert.Contains("before the DEFLATE stream was complete", error.Message);
    }

    [Fact]
    public async Task ReadAsync_ParsesOwnedCscdFixture()
    {
        var fixturePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Cscd", "catalog-sample.cscd");

        var catalog = await ReadRecordsAsync(fixturePath);
        Assert.True(catalog.Count >= 5);
        Assert.Contains(catalog, entry => entry.Path == @"[Disk]\Games\Doom.exe");
        Assert.Contains(catalog, entry => entry.Path == @"[Disk]\Pictures" && entry.Kind == CatalogItemKind.Folder);
    }

    [Fact]
    public async Task ReadAsync_ParsesPathWithSquareBrackets()
    {

        // Create test content with a path that contains square brackets
        var testContent = @"[1MB] [Disk]\Games\Doom.exe
[512KB] [Disk]\Music\Song [Remix].mp3
[Disk]\Software [2023]
[2GB] [Disk]\Backup\Archive [2022-12-31].zip
";

        using var files = new TestFiles();
        var source = await files.CompressAsync(testContent);
        var catalog = await ReadRecordsAsync(source);
        Assert.True(catalog.Count >= 4);

        Assert.Contains(catalog, entry => entry.Path == @"[Disk]\Games\Doom.exe" && entry.Size == 1048576);
        Assert.Contains(catalog, entry => entry.Path == @"[Disk]\Music\Song [Remix].mp3" && entry.Size == 524288);
        Assert.Contains(catalog, entry => entry.Path == @"[Disk]\Software [2023]" && entry.Kind == CatalogItemKind.Folder);
        Assert.Contains(catalog, entry => entry.Path == @"[Disk]\Backup\Archive [2022-12-31].zip" && entry.Size == 2147483648);
    }

    [Theory]
    [InlineData("1,50181961 GB   ", 1612566527L)]
    [InlineData("455,15625  KB   ", 466080L)]
    [InlineData("1.5 MB", 1572864L)]
    [InlineData("8 Bits", 1L)]
    [InlineData("0 Bits", 0L)]
    [InlineData("1024 Bytes", 1024L)]
    [InlineData("1 TB", 1099511627776L)]
    public async Task ReadAsync_ParsesLegacyLeafSize(string token, long expected)
    {
        using var files = new TestFiles();
        var source = await files.CompressAsync($"[Gamez]\\Folder [2023]\\[{token}] File [Remix].iso");
        var entry = Assert.Single(await ReadRecordsAsync(source), item => item.Kind == CatalogItemKind.File);
        Assert.Equal(@"[Gamez]\Folder [2023]\File [Remix].iso", entry.Path);
        Assert.Equal(expected, entry.Size);
    }

    [Theory]
    [InlineData("[Disk]")]
    [InlineData(@"[Disk]\Folder [2023]")]
    [InlineData(@"[Disk]\Folder\[unknown] File.txt")]
    [InlineData(@"[Disk]\[999999999999999999999999999999 TB] File.txt")]
    public async Task ReadAsync_PreservesPathsWithoutValidSizes(string path)
    {
        using var files = new TestFiles();
        var source = await files.CompressAsync("# comment\n\n" + path);
        var entry = Assert.Single(await ReadRecordsAsync(source), item => item.Path == path);
        Assert.Equal(path, entry.Path);
        Assert.True(entry.Kind is CatalogItemKind.Folder or CatalogItemKind.Media);
    }

    [Theory]
    [InlineData(0L, "0          Bits ")]
    [InlineData(1024L, "1024       Bytes")]
    [InlineData(1048576L, "1024       KB   ")]
    [InlineData(1073741824L, "1024       MB   ")]
    [InlineData(1099511627776L, "1024       GB   ")]
    [InlineData(2199023255552L, "2          TB   ")]
    [InlineData(1200L, "1.171875   KB   ")]
    public async Task WriteAsync_UsesLegacyLayoutAndPadding(long bytes, string token)
    {
        using var files = new TestFiles();
        var length = await WriteRecordsAsync(files.Output, [PathRecord(@"[Disk]\Folder\File.txt", bytes)]);
        await using var target = File.OpenRead(files.Output);
        Assert.Equal(target.Length, length);
        using var deflate = new DeflateStream(target, CompressionMode.Decompress, leaveOpen: true);
        using var reader = new StreamReader(deflate);
        Assert.Equal($"[Disk]\\Folder\\[{token}] File.txt" + Environment.NewLine, await reader.ReadToEndAsync());
    }

    [Fact]
    public async Task ReadWriteReadAsync_PreservesHistoricalCatalog()
    {
        var fixturePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Cscd", "gamez.scd");
        if (!File.Exists(fixturePath))
        {
            return;
        }

        var text = await File.ReadAllTextAsync(fixturePath);
        using var files = new TestFiles();
        var source = await files.CompressAsync(text);
        var catalog = await ReadRecordsAsync(source);
        Assert.NotEmpty(catalog);
        var file = Assert.Single(catalog, item => item.Path == @"[Gamez]\Jill of the Jungle episodes 1-3 [Epic Megagames][1992].rar");
        Assert.Equal(466080L, file.Size);
        await WriteRecordsAsync(files.Output, catalog);
        var reparsed = await ReadRecordsAsync(files.Output);
        Assert.Equal(catalog.Count, reparsed.Count);
        for (var i = 0; i < catalog.Count; i++)
        {
            Assert.Equal(catalog[i].Id, reparsed[i].Id);
            Assert.Equal(catalog[i].ParentId, reparsed[i].ParentId);
            Assert.Equal(catalog[i].Kind, reparsed[i].Kind);
            // The original writer truncates its numeric field to ten characters.
            Assert.InRange(Math.Abs(catalog[i].Size - reparsed[i].Size), 0, 1024);
        }
    }

    [Fact]
    public async Task WriteAndReadAsync_RoundTripsCompressedCatalog()
    {
        using var files = new TestFiles();
        CatalogItem[] records =
        [
            PathRecord(@"[Disk]\Games\  Doom.exe", 1_048_576),
            PathRecord(@"[Disk]\Games\Readme.txt")
        ];
        await WriteRecordsAsync(files.Output, records);

        var parsed = await ReadRecordsAsync(files.Output);
        Assert.Contains(parsed, entry => entry.Path == @"[Disk]\Games\  Doom.exe");
        Assert.Contains(parsed, entry => entry.Path == @"[Disk]\Games\Readme.txt");
    }

    [Theory]
    [InlineData("https://example.test/Folder/File.txt", "https://example.test/Folder/File.txt")]
    [InlineData(null, @"https:\\example.test\Folder\File.txt")]
    public async Task WriteAsync_UsesHostAncestryForDetachedRecords(string? detachedPath, string expectedPath)
    {
        using var files = new TestFiles();
        var record = new CatalogItem("file", "File.txt", CatalogItemKind.File)
        {
            ParentId = "not-in-output",
            Path = "/https://example.test/Folder/File.txt",
            Size = 24,
            Properties = new SkyCD.SDK.Properties.PropertiesCollection { [KnownPropertyKeys.FullName] = detachedPath }
        };
        await WriteRecordsAsync(files.Output, [record]);

        var parsed = Assert.Single(await ReadRecordsAsync(files.Output), entry => entry.Path == expectedPath);
        Assert.Equal(expectedPath, parsed.Path);
        Assert.Equal(24, parsed.Size);
    }

    [Fact]
    public async Task WriteAsync_PreservesRootLevelLibraryFolder()
    {
        using var files = new TestFiles();
        CatalogItem[] records =
        [
            new("library", "Library", CatalogItemKind.Folder),
            new("root", "Disk", CatalogItemKind.Media) { ParentId = "library" },
            new("file", "Readme.txt", CatalogItemKind.File) { ParentId = "root", Size = 12 }
        ];
        await WriteRecordsAsync(files.Output, records);

        var parsed = await ReadRecordsAsync(files.Output);
        Assert.Equal(3, parsed.Count);
        Assert.Equal(@"Library\", parsed[0].Path);
        Assert.Equal(@"Library\Disk\", parsed[1].Path);
        Assert.Equal(@"Library\Disk\Readme.txt", parsed[2].Path);
    }

    [Fact]
    public async Task WriteAsync_ObservesCancellationWhileReadingRecords()
    {
        using var files = new TestFiles();
        using var cancellation = new CancellationTokenSource();
        CatalogItem[] records = [new("folder", "Photos", CatalogItemKind.Folder)];
        var cancelled = records.ToAsyncEnumerable().Select(record =>
        {
            cancellation.Cancel();
            return record;
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CreatePlugin().WriteAsync(files.Output, new StreamingCatalogRepository(cancelled), cancellationToken: cancellation.Token));
        Assert.False(File.Exists(files.Output));
    }

    [Fact]
    public async Task AssessDataLossAsync_ReportsSizePrecision()
    {
        IFileWriter writer = CreatePlugin();
        CatalogItem[] records =
        [
            new("large", "large.dat", CatalogItemKind.File) { Size = 1234567890 },
            new("exact", "exact.dat", CatalogItemKind.File) { Size = 1200 },
            new("folder", "Folder", CatalogItemKind.Folder) { Size = 1234567890 }
        ];

        var losses = await writer.AssessDataLossAsync("catalog.cscd", new InMemoryCatalogRepository(records));

        var loss = Assert.Single(losses, item => item.Name == FileFormatDataLossFields.SizePrecision);
        Assert.Equal(1, loss.AffectedCount);
        Assert.Contains("large.dat: 1234567890 bytes", loss.Sample);
    }

    [Theory]
    [InlineData("# Photos")]
    [InlineData("  # Photos")]
    public async Task WriteAsync_RejectsCommentPathsBeforeCreatingTheFile(string name)
    {
        using var files = new TestFiles();
        CatalogItem[] records =
        [
            new("1", "Photos", CatalogItemKind.Folder),
            new("2", name, CatalogItemKind.Folder)
        ];

        var error = await Assert.ThrowsAnyAsync<IOException>(() => WriteRecordsAsync(files.Output, records));

        Assert.Contains("read as a comment", error.Message);
        Assert.False(File.Exists(files.Output));
    }

    [Fact]
    public async Task WriteAsync_RequiresTheLegacyProviderBeforeCreatingTheFile()
    {
        using var files = new TestFiles();
        var plugin = CreatePlugin();
        ((IRequiredPluginConsumer)plugin).InitializeRequiredPlugin(null);

        await Assert.ThrowsAnyAsync<IOException>(() =>
            plugin.WriteAsync(files.Output, new InMemoryCatalogRepository(Array.Empty<CatalogItem>())));

        Assert.False(File.Exists(files.Output));
    }

    private static LegacyCscdPlugin CreatePlugin()
    {
        var plugin = new LegacyCscdPlugin();
        ((IRequiredPluginConsumer)plugin).InitializeRequiredPlugin(new LegacyProvider());
        return plugin;
    }

    private sealed class LegacyProvider : IPluginServiceContainer
    {
        private readonly LegacyTextCatalogService service = new();

        public TService? GetService<TService>() where TService : class => null;

        public object? GetService(string key) => key == LegacyTextCatalogService.ServiceKey ? service : null;
    }

    private static Task<long> WriteRecordsAsync(string path, IEnumerable<CatalogItem> records) =>
        CreatePlugin().WriteAsync(path, new InMemoryCatalogRepository(records));

    private static async Task<IReadOnlyList<CatalogItem>> ReadRecordsAsync(string path)
    {
        using var catalog = new InMemoryCatalogRepository();
        await CreatePlugin().ReadAsync(path, catalog);
        var records = catalog.Items.GetAll();
        var metadata = catalog.Properties;
        var result = await records.ToArrayAsync();
        Assert.Empty(metadata);
        return result;
    }

    private static CatalogItem PathRecord(string path, long? size = null) =>
        new(string.Empty, string.Empty, size is null ? CatalogItemKind.Folder : CatalogItemKind.File)
        {
            Path = path,
            Size = size.GetValueOrDefault()
        };

    private sealed class TestFiles : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("skycd-cscd-tests-");

        public string Output => Path.Combine(directory.FullName, "output.cscd");

        private string Source => Path.Combine(directory.FullName, "input.cscd");

        public string WriteSource(byte[] bytes)
        {
            File.WriteAllBytes(Source, bytes);
            return Source;
        }

        public async Task<string> CompressAsync(string text)
        {
            await using var stream = File.Create(Source);
            await using var compressed = new DeflateStream(stream, CompressionMode.Compress);
            await using var writer = new StreamWriter(compressed);
            await writer.WriteAsync(text);
            return Source;
        }

        public void Dispose() => directory.Delete(recursive: true);
    }
}
