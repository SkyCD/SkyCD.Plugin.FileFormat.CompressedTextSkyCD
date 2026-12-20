using SkyCD.SDK.Services;
using SkyCD.SDK.Localization;
using Xunit;

namespace SkyCD.Plugin.FileFormat.CompressedTextSkyCD.Tests;

public sealed class ExceptionCatalogTests
{
    [Fact]
    public void CapabilityRegistersEnglishAndLithuanianExceptionCatalogs()
    {
        var registry = new RecordingRegistry();
        _ = new LegacyCscdPlugin(new LegacyCscdPluginTests.LegacyProvider(false), registry);

        var catalog = Assert.IsType<EmbeddedTranslationCatalog>(registry.Catalog);
        Assert.Equivalent(new[] { "en", "lt" }, catalog.SupportedCultures);
        Assert.Contains("truncated_cscd_exception:", catalog.GetCatalog("en"));
        Assert.Contains("truncated_cscd_exception:", catalog.GetCatalog("lt"));
        Assert.Contains("legacy_https_dot_segment_exception:", catalog.GetCatalog("en"));
        Assert.Contains("legacy_https_dot_segment_exception:", catalog.GetCatalog("lt"));
    }

    private sealed class RecordingRegistry : ITranslationService
    {
        public EmbeddedTranslationCatalog? Catalog { get; private set; }

        public void RegisterCatalog(EmbeddedTranslationCatalog catalog) => Catalog = catalog;

        public System.Collections.Generic.IReadOnlyList<SkyCD.SDK.Capabilities.AutoTranslation.ConfiguredAutomaticTranslator>
            ConfiguredAutomaticTranslators => [];

        public System.Threading.Tasks.Task<string> DoAutomaticTranslatationAsync(string serviceId, string text,
            string? langFrom, string langTo, System.Threading.CancellationToken cancellationToken = default)
            => throw new System.NotSupportedException();
    }
}
