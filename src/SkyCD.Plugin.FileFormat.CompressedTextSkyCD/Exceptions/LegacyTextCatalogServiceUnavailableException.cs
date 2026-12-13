using System.IO;

namespace SkyCD.Plugin.FileFormat.CompressedTextSkyCD.Exceptions;

internal sealed class LegacyTextCatalogServiceUnavailableException()
    : IOException("Install and enable Legacy SkyCD Formats 3.0.5 or later to read or write compressed SkyCD catalogs.");
