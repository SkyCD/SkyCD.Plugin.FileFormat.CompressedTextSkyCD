using System.IO;

namespace SkyCD.Plugin.FileFormat.LegacySkyCD.Exceptions;

internal sealed class LegacyCommentPathException(string path)
    : IOException($"The legacy text catalog cannot save '{path}' because it would be read as a comment.");
