using System;

namespace SkyCD.FileFormats;

internal static class LegacyHttpsPaths
{
    internal static string? Compose(string parentPath, string name, bool allowExplicitUrl)
    {
        if (allowExplicitUrl && TryGetUri(name, out _))
        {
            // An explicit URL owns its own path, query and fragment.
            return name.Trim();
        }

        if (!TryGetUri(parentPath, out var parent))
        {
            return null;
        }

        if (name is "." or "..")
        {
            throw new LegacyHttpsDotSegmentException(name);
        }

        var path = parent.GetLeftPart(UriPartial.Path);
        var separator = path.EndsWith('/') ? string.Empty : "/";
        return path + separator + Uri.EscapeDataString(name);
    }

    private static bool TryGetUri(string path, out Uri uri)
    {
        if (Uri.TryCreate(path, UriKind.Absolute, out var candidate) &&
            candidate.Scheme == Uri.UriSchemeHttps)
        {
            uri = candidate;
            return true;
        }

        uri = null!;
        return false;
    }
}
