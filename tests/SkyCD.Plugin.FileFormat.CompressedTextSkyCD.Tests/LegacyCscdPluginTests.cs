using SkyCD.SDK.Properties;
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.IO.Compression;
using System.Threading.Tasks;
using SkyCD.SDK.Capabilities.FileFormats;
using SkyCD.Plugin.FileFormat.CompressedTextSkyCD;
using Xunit;
using SkyCD.SDK.Capabilities.Catalog;

namespace SkyCD.Plugin.FileFormat.CompressedTextSkyCD.Tests;

public class LegacyCscdPluginTests
{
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
        Assert.Equal(5, catalog.Count);
        Assert.Contains(catalog, entry => entry.Path == @"[Disk]\Games\Doom.exe");
        Assert.Contains(catalog, entry => entry.Path == @"[Disk]\Pictures" && entry.Kind == CatalogRecordKind.Folder);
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
        Assert.Equal(4, catalog.Count);

        Assert.Contains(catalog, entry => entry.Path == @"[Disk]\Games\Doom.exe" && entry.Size == 1048576);
        Assert.Contains(catalog, entry => entry.Path == @"[Disk]\Music\Song [Remix].mp3" && entry.Size == 524288);
        Assert.Contains(catalog, entry => entry.Path == @"[Disk]\Software [2023]" && entry.Kind == CatalogRecordKind.Folder);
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
        var entry = Assert.Single(await ReadRecordsAsync(source));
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
        var entry = Assert.Single(await ReadRecordsAsync(source));
        Assert.Equal(path, entry.Path);
        Assert.Equal(CatalogRecordKind.Folder, entry.Kind);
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
        Assert.Equal(466080L, catalog[0].Size);
        Assert.Equal(@"[Gamez]\Jill of the Jungle episodes 1-3 [Epic Megagames][1992].rar", catalog[0].Path);
        await WriteRecordsAsync(files.Output, catalog);
        var reparsed = await ReadRecordsAsync(files.Output);
        Assert.Equal(catalog.Count, reparsed.Count);
        for (var i = 0; i < catalog.Count; i++)
        {
            Assert.Equal(catalog[i].Path, reparsed[i].Path);
            Assert.Equal(CatalogRecordKind.File, catalog[i].Kind);
            Assert.Equal(CatalogRecordKind.File, reparsed[i].Kind);
            // The original writer truncates its numeric field to ten characters.
            Assert.InRange(Math.Abs(catalog[i].Size - reparsed[i].Size), 0, 1024);
        }
    }

    [Fact]
    public async Task WriteAndReadAsync_RoundTripsCompressedCatalog()
    {
        using var files = new TestFiles();
        CatalogRecord[] records =
        [
            PathRecord(@"[Disk]\Games\  Doom.exe", 1_048_576),
            PathRecord(@"[Disk]\Games\Readme.txt")
        ];
        await WriteRecordsAsync(files.Output, records);

        var parsed = await ReadRecordsAsync(files.Output);
        Assert.Equal(2, parsed.Count);
        Assert.Equal(@"[Disk]\Games\  Doom.exe", parsed[0].Path);
    }

    [Theory]
    [InlineData("https://example.test/Folder/File.txt", "https://example.test/Folder/File.txt")]
    [InlineData(null, @"https:\\example.test\Folder\File.txt")]
    public async Task WriteAsync_UsesHostAncestryForDetachedRecords(string? detachedPath, string expectedPath)
    {
        using var files = new TestFiles();
        var record = new CatalogRecord("file", "File.txt", CatalogRecordKind.File)
        {
            ParentId = "not-in-output",
            Path = "/https://example.test/Folder/File.txt",
            Size = 24,
            Properties = new Dictionary<string, object?> { [KnownPropertyKeys.FullName] = detachedPath }
        };
        await WriteRecordsAsync(files.Output, [record]);

        var parsed = Assert.Single(await ReadRecordsAsync(files.Output));
        Assert.Equal(expectedPath, parsed.Path);
        Assert.Equal(24, parsed.Size);
    }

    [Fact]
    public async Task WriteAsync_OmitsTheSyntheticLibraryRoot()
    {
        using var files = new TestFiles();
        CatalogRecord[] records =
        [
            new("library", "Library", CatalogRecordKind.Folder),
            new("root", "Disk", CatalogRecordKind.Media) { ParentId = "library" },
            new("file", "Readme.txt", CatalogRecordKind.File) { ParentId = "root", Size = 12 }
        ];
        await WriteRecordsAsync(files.Output, records);

        var parsed = await ReadRecordsAsync(files.Output);
        Assert.Equal(2, parsed.Count);
        Assert.Equal(@"Disk\", parsed[0].Path);
        Assert.Equal(@"Disk\Readme.txt", parsed[1].Path);
    }

    [Fact]
    public async Task WriteAsync_OmitsNullParentRootRegardlessOfItsName()
    {
        using var files = new TestFiles();
        CatalogRecord[] records =
        [
            new("root", "Renamed root", CatalogRecordKind.Folder),
            new("folder", "Actual folder", CatalogRecordKind.Folder) { ParentId = "root" },
            new("file", "Readme.txt", CatalogRecordKind.File) { ParentId = "folder", Size = 12 }
        ];
        await WriteRecordsAsync(files.Output, records);
        var parsed = await ReadRecordsAsync(files.Output);
        Assert.Equal(@"Actual folder\Readme.txt", Assert.Single(parsed, item => item.Kind == CatalogRecordKind.File).Path);
    }
    [Fact]
    public async Task AssessDataLossAsync_ReportsSizePrecision()
    {
        IFileWriter writer = new LegacyCscdPlugin();
        CatalogRecord[] records = [new("large", "large.dat", CatalogRecordKind.File) { Size = 1234567890 }];

        var losses = await writer.AssessDataLossAsync("catalog.cscd", records.ToAsyncEnumerable());

        Assert.Contains(losses, item => item.Name == FileFormatDataLossFields.SizePrecision);
    }

    private static Task<long> WriteRecordsAsync(string path, IEnumerable<CatalogRecord> records) =>
        new LegacyCscdPlugin().WriteAsync(path, records.ToAsyncEnumerable());

    private static async Task<IReadOnlyList<CatalogRecord>> ReadRecordsAsync(string path)
    {
        var (records, metadata) = new LegacyCscdPlugin().ReadAsync(path);
        var result = await records.ToArrayAsync();
        Assert.Empty(metadata);
        return result;
    }

    private static CatalogRecord PathRecord(string path, long? size = null) =>
        new(string.Empty, string.Empty, size is null ? CatalogRecordKind.Folder : CatalogRecordKind.File)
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
