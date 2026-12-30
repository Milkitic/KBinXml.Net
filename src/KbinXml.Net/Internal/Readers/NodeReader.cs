using System;
using System.Runtime.CompilerServices;
using System.Text;

namespace KbinXml.Net.Internal.Readers;

internal ref partial struct NodeReader : IKBinReader
{
    private const int KbinLengthMask = 0xBF;

    private readonly ReadOnlySpan<byte> _span;
    private readonly Encoding _encoding;
    private readonly bool _compressed;

    private int _position;
    private CompressedNameCache _names;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryReadEndElement()
    {
        if ((uint)_position >= (uint)_span.Length ||
            _span[_position] != ((byte)ControlType.NodeEnd | Constants.ArrayFlag))
            return false;

        _position++;
        return true;
    }

    public void Dispose() => _names.Dispose();

    public NodeReader(ReadOnlySpan<byte> span, Encoding encoding, bool compressed)
    {
        _span = span;
        _compressed = compressed;
        _encoding = encoding;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueReadResult<string> ReadString()
    {
        var result = ReadU8();
        var length = result.Value;
        return _compressed
            ? ReadCompressedString(length)
            : ReadUncompressedString(length);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ValueReadResult<string> ReadCompressedString(byte length)
    {
        // length 为未压缩字符数，按 6-bit 换算实际读取字节数
        var spanResult = ReadBytes(SixbitHelper.GetEncodedLength(length));
        var readString = _names.Decode(spanResult.Span, length);
        return new ValueReadResult<string>
        (
            readString
#if USELOG
            , spanResult.ReadStatus
#endif
        );
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private unsafe ValueReadResult<string> ReadUncompressedString(byte length)
    {
        var readSpanResult = ReadBytes((length & KbinLengthMask) + 1);

#if NET8_0_OR_GREATER
        return new ValueReadResult<string>
        (
            _encoding.GetString(readSpanResult.Span)
#if USELOG
            , readSpanResult.ReadStatus
#endif
        );
#else
        fixed (byte* p = readSpanResult.Span)
        {
            return new ValueReadResult<string>
            (
                _encoding.GetString(p, readSpanResult.Span.Length)
#if USELOG
                , readSpanResult.ReadStatus
#endif
            );
        }
#endif
    }
}