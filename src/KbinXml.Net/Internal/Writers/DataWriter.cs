using System;
using System.Buffers;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using KbinXml.Net.Utils;
using Microsoft.IO;

namespace KbinXml.Net.Internal.Writers;

internal ref partial struct DataWriter : IKBinWriter, IDisposable
{
    internal readonly RecyclableMemoryStream Stream;
    private readonly bool _zeroFillGap;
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
        _zeroFillGap = zeroFillGap;
        _encoding = encoding;
        Stream = KbinConverter.RecyclableMemoryStreamManager.GetStream("wd", capacity);
        _disposeStream = true;
        _writeContextManager = new WriteContextManager(zeroFillGap, Stream);
    }

    public DataWriter(bool zeroFillGap, Encoding encoding, RecyclableMemoryStream stream)
    {
        _zeroFillGap = zeroFillGap;
        _encoding = encoding;
        Stream = stream;
        _writeContextManager = new WriteContextManager(zeroFillGap, Stream);
    }

#if !NETSTANDARD2_0
    [SkipLocalsInit]
#endif
    public void WritePrimitive(NodeType type, ReadOnlySpan<char> value, ReadOnlySpan<char> arrayCount, bool strict)
    {
        if (type.IsScalar(!arrayCount.IsEmpty))
        {
            WriteScalar(type, value);
            return;
        }

        var requiredBytes = (uint)type.ElementSize;
        if (!arrayCount.IsEmpty)
        {
            if (!ParseHelper.TryParseUInt32(arrayCount, out var count))
            {
                throw new KbinException($"Invalid array count: {arrayCount.ToString()}");
            }

            requiredBytes *= count;
            WriteU32(requiredBytes);
        }

        if (requiredBytes > int.MaxValue)
        {
            throw new KbinException("Required bytes exceed maximum array size");
        }

        var iRequiredBytes = (int)requiredBytes;
        // 避免小数组的堆分配
        byte[]? arr = null;
        var span = iRequiredBytes <= Constants.MaxStackLength
            ? stackalloc byte[iRequiredBytes]
            : (arr = ArrayPool<byte>.Shared.Rent(iRequiredBytes)).AsSpan(0, iRequiredBytes);

        var builder = new ValueListBuilder<byte>(span);

        try
        {
            if (value.IsEmpty && strict && iRequiredBytes > 0)
                throw new KbinException($"Node requires {iRequiredBytes} bytes but has no text value.");

            var bytesWritten = type.ParseValues(ref builder, arrayCount, value,
                iRequiredBytes, strict);
            // 处理可能的字节数不足情况
            if (bytesWritten != iRequiredBytes)
            {
                if (strict)
                {
                    throw new KbinArrayCountMissMatchException(arrayCount.ToString(),
                        builder.Length / type.Size);
                }

                // 填充剩余字节
                builder.AppendZeros(iRequiredBytes - bytesWritten);
            }

            // 数组固定按 32-bit 对齐，单个向量仍按总字节数对齐
            var builderSpan = builder.AsSpan();
            if (!arrayCount.IsEmpty)
            {
                Write32BitAligned(builderSpan);
            }
            else
            {
                WriteBytes(builderSpan);
            }
        }
        finally
        {
            builder.Dispose();
            if (arr != null) ArrayPool<byte>.Shared.Return(arr);
        }
    }

    private void WriteScalar(NodeType type, ReadOnlySpan<char> value)
    {
        Span<byte> buffer = stackalloc byte[type.Size];
        try
        {
            type.Converter.Deserialize(buffer, value);
        }
        catch (Exception e)
        {
            throw new KbinException(
                $"Error while writing data '{value.ToString()}'. See InnerException for more information.",
                e);
        }

        WriteBytes(buffer);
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

        // 先写入长度
        WriteU32((uint)length);

        var alignedLength = _zeroFillGap ? (length + 3) & ~3 : length;

        var buffer = _writeContextManager.BeginWrite32Sequential(alignedLength);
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
        if (_zeroFillGap)
        {
            // 同时写入结尾的0字节和padding字节
            var clearLength = alignedLength - bytesWritten;
            Debug.Assert(clearLength > 0); // clearLength总是大于0

            buffer.Slice(bytesWritten, clearLength).Clear();
        }
        else
        {
            buffer[bytesWritten] = 0; // 添加结尾的0字节
        }

        _writeContextManager.EndWrite32();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteBinary(ReadOnlySpan<char> value)
    {
        // 计算二进制数据的长度（每两个字符表示一个字节）
        var length = value.Length >> 1;

        // 先写入长度
        WriteU32((uint)length);

        var alignedLength = _zeroFillGap ? (length + 3) & ~3 : length;

        var buffer = _writeContextManager.BeginWrite32Sequential(alignedLength);
#if NET9_0_OR_GREATER
        Convert.FromHexString(value, buffer, out _, out _);
#else
        HexConverter.TryDecodeFromUtf16(value, buffer.Slice(0, length));
#endif
        if (_zeroFillGap)
        {
            var padding = alignedLength - length;
            if (padding != 0)
            {
                buffer.Slice(length, padding).Clear();
            }
        }

        _writeContextManager.EndWrite32();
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