using System;

namespace SkyCD.FileFormats;

internal sealed class LegacyHttpsDotSegmentException : Exception
{
    internal LegacyHttpsDotSegmentException(string name)
        : base($"The legacy catalog cannot represent '{name}' as a child of an HTTPS path.")
    {
        Data[LegacyWriteErrorData.HttpsDotSegment] = name;
    }
}
