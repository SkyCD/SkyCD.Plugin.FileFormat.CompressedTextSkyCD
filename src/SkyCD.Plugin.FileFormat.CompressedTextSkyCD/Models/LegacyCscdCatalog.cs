using System.Collections.Generic;

namespace SkyCD.Plugin.FileFormat.CompressedTextSkyCD.Models;

public sealed class LegacyCscdCatalog
{
    public List<LegacyCscdEntry> Entries { get; } = [];
}