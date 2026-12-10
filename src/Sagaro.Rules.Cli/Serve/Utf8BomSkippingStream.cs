namespace Sagaro.Rules.Cli.Serve;

/// <summary>
/// A read-only view of <c>serve</c>'s stdin without a leading UTF-8 BOM. A .NET Framework host (VS) with a UTF-8 console
/// code page can write EF BB BF before the first message, which would break LSP framing (the header must start the
/// stream). Any other first bytes, including a partial BOM, come through unchanged.
/// </summary>
internal sealed class Utf8BomSkippingStream(Stream inner) : Stream
{
    private readonly byte[] _prefix = new byte[3];
    private int _prefixLength = -1;
    private int _prefixOffset;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        if (_prefixLength < 0)
        {
            int read = 0;
            while (read < _prefix.Length)
            {
                int n = inner.Read(_prefix, read, _prefix.Length - read);
                if (n == 0)
                {
                    break;
                }

                read += n;
            }

            SetPrefix(read);
        }

        int taken = TakePrefix(buffer);
        return taken > 0 || buffer.IsEmpty ? taken : inner.Read(buffer);
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_prefixLength < 0)
        {
            int read = 0;
            while (read < _prefix.Length)
            {
                int n = await inner.ReadAsync(_prefix.AsMemory(read), cancellationToken).ConfigureAwait(false);
                if (n == 0)
                {
                    break;
                }

                read += n;
            }

            SetPrefix(read);
        }

        int taken = TakePrefix(buffer.Span);
        return taken > 0 || buffer.IsEmpty ? taken : await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>Keeps the first bytes for the caller unless they are exactly a BOM.</summary>
    private void SetPrefix(int read)
    {
        bool bom = read == 3 && _prefix[0] == 0xEF && _prefix[1] == 0xBB && _prefix[2] == 0xBF;
        _prefixLength = bom ? 0 : read;
    }

    private int TakePrefix(Span<byte> buffer)
    {
        int count = Math.Min(_prefixLength - _prefixOffset, buffer.Length);
        _prefix.AsSpan(_prefixOffset, count).CopyTo(buffer);
        _prefixOffset += count;
        return count;
    }
}
