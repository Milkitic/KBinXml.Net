using System;
using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;
using KbinXml.Net.Utils;
using Microsoft.IO;

namespace KbinXml.Net.Internal.Writers;

internal ref partial struct DataWriter : IKBinWriter, IDisposable
{
    internal readonly RecyclableMemoryStream Stream;
    private readonly Encoding _encoding;
    private readonly bool _disposeStream;

    private WriteContextManager _writeContextManager;

    public DataWriter(Encoding encoding, int capacity = 0) : this(true, encoding, capacity)
    {
    }

    public DataWriter(Encoding encoding, RecyclableMemoryStream stream) : this(true, encoding, stream)
    {
    }

    public DataWriter(bool zeroFillGap, Encoding encoding, int capacity = 0)
    {
        _encoding = encoding;
        Stream = KbinConverter.RecyclableMemoryStreamManager.GetStream("wd", capacity);
        _disposeStream = true;
        _writeContextManager = new WriteContextManager(zeroFillGap, Stream);
    }

    public DataWriter(bool zeroFillGap, Encoding encoding, RecyclableMemoryStream stream)
    {
        _encoding = encoding;
        Stream = stream;
        _writeContextManager = new WriteContextManager(zeroFillGap, Stream);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WritePrimitive(NodeType type, ReadOnlySpan<char> value, ReadOnlySpan<char> arrayCount, bool strict)
    {
        var isArray = !arrayCount.IsEmpty;
        if (type.IsScalar(isArray))
        {
            // 1/2 字节类型需走 8/16-bit 对齐回填，先在栈上序列化；其余直接写入 32-bit 缓冲区
            var bytes = type.Size < 4
                ? stackalloc byte[type.Size]
                : _writeContextManager.BeginWrite32(type.Size);
            try
            {
                type.Converter.Deserialize(bytes, value);
            }
            catch (Exception e)
            {
                throw new KbinException(
                    $"Error while writing data '{value.ToString()}'. See InnerException for more information.", e);
            }

            if (type.Size < 4)
                WriteBytes(bytes);
            else
                _writeContextManager.EndWrite32();
            return;
        }

        WriteValues(type, value, arrayCount, strict);
    }

    private void WriteValues(NodeType type, ReadOnlySpan<char> value, ReadOnlySpan<char> arrayCount, bool strict)
    {
        Span<byte> destination;
        if (!arrayCount.IsEmpty)
        {
            if (!ParseHelper.TryParseUInt32(arrayCount, out var count))
                throw new KbinException($"Invalid array count: {arrayCount.ToString()}");
            // 预留 4 字节长度头和最多 3 字节对齐填充，防止总长度溢出 int.MaxValue
            if (count > (int.MaxValue - sizeof(int) - 3) / type.ElementSize)
                throw new KbinException("Required bytes exceed maximum array size");

            destination = BeginLengthPrefixed((int)count * type.ElementSize);
        }
        else if (type.ElementSize == 2)
        {
            // 2 字节向量（如 2s8 / 2u8）按 16-bit 对齐写入
            Span<byte> pair = stackalloc byte[2];
            type.ParseValues(pair, value, arrayCount, strict);
            Write16BitAligned(pair);
            return;
        }
        else
        {
            destination = _writeContextManager.BeginWrite32(type.ElementSize);
        }

        type.ParseValues(destination, value, arrayCount, strict);
        _writeContextManager.EndWrite32();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteByte(byte singleByte)
    {
        Write8BitAligned(singleByte);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteBytes(scoped ReadOnlySpan<byte> buffer)
    {
        switch (buffer.Length)
        {
            case 1:
                Write8BitAligned(buffer[0]);
                break;

            case 2:
                Write16BitAligned(buffer);
                break;

            default:
                Write32BitAligned(buffer);
                break;
        }
    }

#if !NETSTANDARD2_0 && !NETFRAMEWORK
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteString(ReadOnlySpan<char> value)
    {
#else
    public void WriteString(ReadOnlySpan<char> span)
    {
        var value = span.ToString();
#endif
        // 计算编码后的字节长度（包括结尾的0字节）
        var byteCount = _encoding.GetByteCount(value);
        var length = byteCount + 1;

        var buffer = BeginLengthPrefixed(length);
#if !NETSTANDARD2_0 && !NETFRAMEWORK
        var bytesWritten = _encoding.GetBytes(value, buffer);
#else
        var bytesWritten = byteCount;
        using (var rentedArray = new RentedArray<byte>(ArrayPool<byte>.Shared, bytesWritten))
        {
            var bytesEncoded = _encoding.GetBytes(value, 0, value.Length, rentedArray.Array, 0);
            rentedArray.Array.AsSpan(0, bytesEncoded).CopyTo(buffer);
        }
#endif
        buffer[bytesWritten] = 0;
        _writeContextManager.EndWrite32();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteBinary(ReadOnlySpan<char> value)
    {
        // 计算二进制数据的长度（每两个字符表示一个字节）
        var length = value.Length >> 1;

        var buffer = BeginLengthPrefixed(length);
#if NET9_0_OR_GREATER
        Convert.FromHexString(value, buffer, out _, out _);
#else
        HexConverter.TryDecodeFromUtf16(value, buffer);
#endif
        _writeContextManager.EndWrite32();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Span<byte> BeginLengthPrefixed(int length)
    {
        var buffer = _writeContextManager.BeginWrite32(sizeof(int) + length);
        BitConverterHelper.WriteBeBytes(buffer, length);
        return buffer.Slice(sizeof(int));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Write8BitAligned(byte value)
    {
        _writeContextManager.Write8(value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Write16BitAligned(scoped ReadOnlySpan<byte> span)
    {
        _writeContextManager.Write16(span);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Write32BitAligned(scoped ReadOnlySpan<byte> span)
    {
        _writeContextManager.Write32(span);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void FinalizeData()
    {
        _writeContextManager.FinalizeData();
    }

    public void Dispose()
    {
        if (_disposeStream)
            Stream.Dispose();
    }

    internal byte[] DebugGetArray()
    {
        FinalizeData();
        return Stream.ToArray();
    }
}