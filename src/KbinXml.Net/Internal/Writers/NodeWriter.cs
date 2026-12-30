using System;
using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;
using KbinXml.Net.Utils;
using Microsoft.IO;

namespace KbinXml.Net.Internal.Writers;

internal partial struct NodeWriter
{
    private SectionBuffer _buffer;
    public RecyclableMemoryStream Stream => _buffer.Commit();
    public WrittenSection Finish() => _buffer.Finish();
    public readonly bool Compressed;

    private readonly Encoding _encoding;
    private CompressedNameCache _names;
    private readonly bool _disposeStream;

    public NodeWriter(bool compressed, Encoding encoding, int capacity = 0)
    {
        if (capacity > 0)
            _buffer = new SectionBuffer(KbinConverter.RecyclableMemoryStreamManager.GetStream("wn", capacity));
        Compressed = compressed;
        _encoding = encoding;
        _disposeStream = true;
    }

    public NodeWriter(bool compressed, Encoding encoding, RecyclableMemoryStream stream)
    {
        _buffer = new SectionBuffer(stream);
        Compressed = compressed;
        _encoding = encoding;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteNode(byte code, string value)
    {
        if (Compressed)
        {
            _names.Write(ref _buffer, code, value);
        }
        else
        {
            WriteU8(code);
            if (value.Length is 0 or > 64)
            {
                throw new ArgumentOutOfRangeException(nameof(value),
                    $"Uncompressed string length must be between 1 and 64. Actual: {value.Length}");
            }

            // 非压缩名称长度：bit 6 置位，低 6 位存 length - 1（范围 1..64）
            WriteU8((byte)((value.Length - 1) | (1 << 6)));

#if NET8_0_OR_GREATER
            var size = _encoding.GetByteCount(value);
            _encoding.GetBytes(value.AsSpan(), _buffer.Reserve(size));
#else
            using (var rentedArray = new RentedArray<byte>(ArrayPool<byte>.Shared, value.Length * 4))
            {
                int bytesEncoded = _encoding.GetBytes(value, 0, value.Length, rentedArray.Array, 0);
                WriteBytes(rentedArray.Array.AsSpan(0, bytesEncoded));
            }
#endif
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Obsolete("This method has degraded performance and should be avoided.")]
    public byte[] ToArray()
    {
        return Stream.ToArray();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose()
    {
        _names.Dispose();
        _buffer.Dispose(_disposeStream);
    }
}