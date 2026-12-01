namespace HabitGrid.Data.V3;

/// <summary>
/// Luồng đọc có giới hạn trần số byte thực tế đã giải nén — chống tấn công Zip Bomb ngay cả khi
/// header <c>ZipArchiveEntry.Length</c> bị giả mạo nhỏ hơn kích thước thật.
/// </summary>
public sealed class BoundedReadStream : Stream
{
    private readonly Stream _inner;
    private readonly long _maxBytes;
    private readonly bool _leaveOpen;
    private long _totalRead;

    public BoundedReadStream(Stream inner, long maxBytes, bool leaveOpen = false)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        _maxBytes = maxBytes;
        _leaveOpen = leaveOpen;
    }

    public long MaxBytes => _maxBytes;

    public long TotalBytesRead => _totalRead;

    public override bool CanRead => _inner.CanRead;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => _totalRead;
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        if (buffer.IsEmpty)
        {
            return 0;
        }

        var remaining = _maxBytes - _totalRead;
        if (remaining <= 0)
        {
            Span<byte> probe = stackalloc byte[1];
            if (_inner.Read(probe) > 0)
            {
                throw ExceededException();
            }

            return 0;
        }

        var toRead = (int)Math.Min(buffer.Length, remaining);
        var read = _inner.Read(buffer[..toRead]);
        _totalRead += read;

        if (read == remaining && buffer.Length > remaining)
        {
            Span<byte> probe = stackalloc byte[1];
            if (_inner.Read(probe) > 0)
            {
                throw ExceededException();
            }
        }

        return read;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (buffer.IsEmpty)
        {
            return 0;
        }

        var remaining = _maxBytes - _totalRead;
        if (remaining <= 0)
        {
            var probe = new byte[1];
            if (await _inner.ReadAsync(probe, cancellationToken).ConfigureAwait(false) > 0)
            {
                throw ExceededException();
            }

            return 0;
        }

        var toRead = (int)Math.Min(buffer.Length, remaining);
        var read = await _inner.ReadAsync(buffer[..toRead], cancellationToken).ConfigureAwait(false);
        _totalRead += read;

        if (read == remaining && buffer.Length > remaining)
        {
            var probe = new byte[1];
            if (await _inner.ReadAsync(probe, cancellationToken).ConfigureAwait(false) > 0)
            {
                throw ExceededException();
            }
        }

        return read;
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_leaveOpen)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        if (!_leaveOpen)
        {
            await _inner.DisposeAsync().ConfigureAwait(false);
        }

        await base.DisposeAsync().ConfigureAwait(false);
    }

    private InvalidDataException ExceededException() =>
        new($"Decompressed stream exceeded maximum allowed size of {_maxBytes} bytes.");
}
