using System.IO;

namespace SkyCD.Plugin.FileFormat.CompressedTextSkyCD.Exceptions;

internal sealed class TruncatedCscdException()
    : IOException("The compressed CSCD catalog ended before the DEFLATE stream was complete.");
