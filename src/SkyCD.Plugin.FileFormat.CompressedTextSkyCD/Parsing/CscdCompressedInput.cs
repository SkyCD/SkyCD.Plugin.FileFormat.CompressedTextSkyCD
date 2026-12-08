using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.Plugin.FileFormat.CompressedTextSkyCD.Exceptions;

namespace SkyCD.Plugin.FileFormat.CompressedTextSkyCD.Parsing;

// DeflateStream requests more input only while its inflater needs bytes. An underlying
// EOF at that point indicates truncation, even if it already yielded some complete lines.
internal sealed class CscdCompressedInput(Stream source) : Stream
{
    public override bool CanRead => source.CanRead;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        CheckRead(source.Read(buffer, offset, count), count);

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer,
        CancellationToken cancellationToken = default) =>
        CheckRead(await source.ReadAsync(buffer, cancellationToken), buffer.Length);

    public override void Flush() => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    private static int CheckRead(int bytesRead, int requested) =>
        bytesRead == 0 && requested > 0 ? throw new TruncatedCscdException() : bytesRead;
}
