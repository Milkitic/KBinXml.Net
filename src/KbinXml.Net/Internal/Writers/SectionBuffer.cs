using System;
using System.Runtime.CompilerServices;
using Microsoft.IO;

namespace KbinXml.Net.Internal.Writers;

// GetMemory 返回的内存在 Advance 前有效。按块提交，避免每个节点或数值单独操作流。
internal struct SectionBuffer
{
    private readonly RecyclableMemoryStream _stream;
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
        Commit();
        _block = _stream.GetMemory(size);
    }

    // 小整数的 4 字节槽可能位于之前已提交的块中。
    public void Patch(int offset, scoped ReadOnlySpan<byte> value)
    {
        if (offset >= _start)
        {
            value.CopyTo(_block.Span.Slice(offset - _start, value.Length));
            return;
        }

        Commit();
        _stream.Position = offset;
        _stream.Write(value);
        _stream.Position = _start;
    }

    public RecyclableMemoryStream Commit()
    {
        if (_used != 0)
        {
            _stream.Advance(_used);
            _start += _used;
            _used = 0;
            _block = default;
        }

        return _stream;
    }
}
