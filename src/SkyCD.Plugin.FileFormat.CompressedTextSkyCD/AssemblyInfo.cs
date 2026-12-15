using SkyCD.SDK.Attributes;
using SkyCD.Plugin.FileFormat.CompressedTextSkyCD;

[assembly: PluginId("SkyCD.Plugin.Legacy.Cscd")]
[assembly: RequiredPlugin(LegacyCscdPlugin.LegacyProviderId)]
[assembly: MinHostVersion("3.0.3")]
