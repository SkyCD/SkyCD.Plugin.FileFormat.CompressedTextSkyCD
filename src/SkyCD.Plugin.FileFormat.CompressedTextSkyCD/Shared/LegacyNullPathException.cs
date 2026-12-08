using System.IO;

namespace SkyCD.Plugin.FileFormat.LegacySkyCD.Exceptions;

internal sealed class LegacyNullPathException()
    : IOException("SCD cannot save an entry path containing a NUL character. Rename the entry or choose another format.");
