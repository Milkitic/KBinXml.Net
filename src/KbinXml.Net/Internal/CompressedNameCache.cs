using System;
using System.Buffers;
using System.Runtime.CompilerServices;
using KbinXml.Net.Internal.Writers;

namespace KbinXml.Net.Internal;

internal struct CompressedNameCache : IDisposable
{
    private const int Capacity = 256;
    private const int SlotSize = 16;
    private const int HeaderSize = 2;
    private const int MaxPayload = SlotSize - HeaderSize;
    private string?[]? _names;
    private byte[]? _bytes;

    // 节点名常带数字后缀，混入末两位以降低 hash 冲突
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Slot(int length, int first, int penultimate, int last)
        => (length * 31 + first * 17 + penultimate * 13 + last) & (Capacity - 1);

    private void Initialize()
    {
        _names = ArrayPool<string?>.Shared.Rent(Capacity);
        // ArrayPool 返回的数组可能残留旧引用，需先清零
        Array.Clear(_names, 0, Capacity);
        _bytes = ArrayPool<byte>.Shared.Rent(Capacity * SlotSize);
    }

    public string Decode(ReadOnlySpan<byte> bytes, byte length)
    {
        if (bytes.Length is < 2 or > MaxPayload)
            return SixbitHelper.Decode(bytes, length);

        if (_names == null) Initialize();
        var slot = Slot(length, bytes[0], bytes[bytes.Length - 2], bytes[bytes.Length - 1]);
        var cached = _names![slot];
        var buffer = _bytes.AsSpan(slot * SlotSize + HeaderSize, bytes.Length);
        // 同时校验字符数和编码字节，避免 hash 冲突或末字节补零导致误命中
        if (cached != null && cached.Length == length && bytes.SequenceEqual(buffer))
            return cached;

        var name = SixbitHelper.Decode(bytes, length);
        bytes.CopyTo(buffer);
        return _names[slot] = name;
    }

    public void Write(ref SectionBuffer output, byte code, string name)
    {
        var length = name.Length;
        var size = SixbitHelper.GetEncodedLength(length);
        // 过短或超出 slot 上限时直接编码写入，跳过缓存
        if (length < 2 || size > MaxPayload)
        {
            var header = output.Reserve(HeaderSize);
            header[0] = code;
            header[1] = (byte)length;
            if (length <= Constants.MaxStackLength)
                SixbitHelper.EncodeSmall(name, output.Reserve(size));
            else
            {
                var stream = output.Commit();
                SixbitHelper.EncodeAndWrite(stream, name);
                output = new SectionBuffer(stream);
            }
            return;
        }

        if (_names == null) Initialize();
        var slot = Slot(length, name[0], name[length - 2], name[length - 1]);
        var buffer = _bytes.AsSpan(slot * SlotSize, size + HeaderSize);
        // XmlReader.NameTable 会复用同名字符串，引用相等即可跳过重复编码
        if (!ReferenceEquals(_names![slot], name))
        {
            SixbitHelper.EncodeSmall(name, buffer.Slice(HeaderSize));
            _names[slot] = name;
        }

        // 同名节点类型可能不同，写入前覆盖 header（code + length）
        buffer[0] = code;
        buffer[1] = (byte)length;
        buffer.CopyTo(output.Reserve(buffer.Length));
    }

    public void Dispose()
    {
        if (_names != null) ArrayPool<string?>.Shared.Return(_names, clearArray: true);
        if (_bytes != null) ArrayPool<byte>.Shared.Return(_bytes);
        this = default;
    }
}