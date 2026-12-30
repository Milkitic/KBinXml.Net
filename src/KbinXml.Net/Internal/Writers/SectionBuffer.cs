using System;
using System.Buffers;
using System.IO;
using System.Runtime.CompilerServices;
using Microsoft.IO;

namespace KbinXml.Net.Internal.Writers;

// GetMemory 返回的内存在 Advance 前有效。按块提交，避免每个节点或数值单独操作流。
internal struct SectionBuffer
{
    private const int InitialSize = 4096;
    private RecyclableMemoryStream? _stream;
    private byte[]? _initial;
    private Memory<byte> _block;
    private int _start;
    private int _used;

    public SectionBuffer(RecyclableMemoryStream stream)
    {
        _stream = stream;
        _start = checked((int)stream.Position);
    }

    public readonly int Length => _start + _used;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<byte> Reserve(int size)
    {
        if (size > _block.Length - _used)
            NextBlock(size);
        var span = _block.Span.Slice(_used, size);
        _used += size;
        return span;
    }

    private void NextBlock(int size)
    {
        // 短报文直接使用池中的小数组。超出首块后仅迁移一次，后续由流分块管理。
        if (_stream == null && _initial == null && size <= InitialSize)
        {
            _initial = ArrayPool<byte>.Shared.Rent(InitialSize);
            _block = _initial;
            return;
        }

        _block = Commit().GetMemory(size);
    }

    // 小整数的 4 字节槽可能位于之前已提交的块中。
    public void Patch(int offset, scoped ReadOnlySpan<byte> value)
    {
        if (offset >= _start)
        {
            value.CopyTo(_block.Span.Slice(offset - _start, value.Length));
            return;
        }

        var stream = Commit();
        stream.Position = offset;
        stream.Write(value);
        stream.Position = _start;
    }

    public RecyclableMemoryStream Commit()
    {
        _stream ??= KbinConverter.RecyclableMemoryStreamManager.GetStream("section");
        if (_initial != null)
        {
            _stream.Write(_initial, 0, _used);
            ArrayPool<byte>.Shared.Return(_initial);
            _initial = null;
        }
        else if (_used != 0)
        {
            _stream.Advance(_used);
        }

        if (_used != 0)
        {
            _start = checked(_start + _used);
            _used = 0;
            _block = default;
        }

        return _stream;
    }

    public WrittenSection Finish()
    {
        if (_stream != null) Commit();
        return new WrittenSection(_initial, _stream, Length);
    }

    public void Dispose(bool ownsStream)
    {
        if (_initial != null) ArrayPool<byte>.Shared.Return(_initial);
        if (_stream != null)
        {
            if (ownsStream) _stream.Dispose();
            else Commit();
        }
        this = default;
    }
}

// 只读视图，生命周期由所属写入器管理。
internal readonly struct WrittenSection(byte[]? bytes, RecyclableMemoryStream? stream, int length)
{
    public int Length => length;

    public void WriteTo(Stream destination)
    {
        if (stream != null) stream.WriteTo(destination);
        else if (bytes != null) destination.Write(bytes, 0, length);
    }

    public void CopyTo(byte[] destination, int offset)
    {
        if (stream != null) stream.WriteTo(destination, 0, length, offset);
        else if (bytes != null) Buffer.BlockCopy(bytes, 0, destination, offset, length);
    }
}
