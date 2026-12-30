using System;
using System.Runtime.CompilerServices;
using System.Text;
using KbinXml.Net.Utils;

namespace KbinXml.Net.Internal.Readers;

internal ref partial struct DataReader : IKBinReader
{
    private readonly ReadOnlySpan<byte> _span;
    private readonly Encoding _encoding;

    private DataPositionTracker _positions;

    public DataReader(ReadOnlySpan<byte> span, Encoding encoding)
    {
        _span = span;
        _encoding = encoding;
    }

    public SpanReadResult ReadBytes(int count)
    {
        return count switch
        {
            1 => ReadBytes8BitAligned(),
            2 => ReadBytes16BitAligned(),
            _ => ReadBytes32BitAligned(count)
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SpanReadResult ReadBytes8BitAligned() => ReadAt(_positions.Take8(), 1, "p8");

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SpanReadResult ReadBytes16BitAligned() => ReadAt(_positions.Take16(), 2, "p16");

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SpanReadResult ReadBytes32BitAligned(int count) => ReadAt(_positions.Take32(count), count, "p32");

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly SpanReadResult ReadAt(int offset, int count, string flag)
    {
        return new SpanReadResult
        (
            ReadBytesSafe(offset, count)
#if USELOG
            , new ReadStatus { Flag = flag, Offset = offset, Length = count }
#endif
        );
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public unsafe ValueReadResult<string> ReadString(int count)
    {
        var spanResult = ReadBytes32BitAligned(count);

        if (spanResult.Span.Length <= 1)
        {
            return new ValueReadResult<string>
            (
                string.Empty
#if USELOG
                , spanResult.ReadStatus
#endif
            );
        }

        var span = spanResult.Span.Slice(0, spanResult.Span.Length - 1);

#if NET8_0_OR_GREATER
        return new ValueReadResult<string>
        (
            _encoding.GetString(span)
#if USELOG
            , spanResult.ReadStatus
#endif
        );
#elif NETSTANDARD2_0
        fixed (byte* p = span)
        {
            return new ValueReadResult<string>
            (
                _encoding.GetString(p, span.Length)
#if USELOG
                , spanResult.ReadStatus
#endif
            );
        }
#endif
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueReadResult<string> ReadBinary(int count, bool upper)
    {
        var spanResult = ReadBytes32BitAligned(count);
        if (spanResult.Span.Length == 0)
        {
            return new ValueReadResult<string>
            (
                string.Empty
#if USELOG
                , spanResult.ReadStatus
#endif
            );
        }

        if (!upper)
            return new ValueReadResult<string>
            (
#if NET9_0_OR_GREATER
                Convert.ToHexStringLower(spanResult.Span)
#else
                ConvertHelper.ToHexString(spanResult.Span, false)
#endif

#if USELOG
                , spanResult.ReadStatus
#endif
            );

        return new ValueReadResult<string>
        (
#if NET8_0_OR_GREATER
            Convert.ToHexString(spanResult.Span)
#else
            ConvertHelper.ToHexString(spanResult.Span, true)
#endif

#if USELOG
            , spanResult.ReadStatus
#endif
        );

    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly ReadOnlySpan<byte> ReadBytesSafe(int offset, int count)
    {
        if (offset >= _span.Length)
        {
            return ReadOnlySpan<byte>.Empty;
        }

        var availableBytes = _span.Length - offset;
        var actualCount = Math.Min(count, availableBytes);

        var slice = _span.Slice(offset, actualCount);
        return slice;
    }
}