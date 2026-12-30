using System;
using System.Runtime.CompilerServices;
using KbinXml.Net.Utils;
using Microsoft.IO;

namespace KbinXml.Net.Internal.Writers;

internal ref struct WriteContextManager
{
    private readonly bool _zeroFillGap;
    private readonly RecyclableMemoryStream _stream;
    private DataPositionTracker _positions;
    private int _advance;

    public WriteContextManager(bool zeroFillGap, RecyclableMemoryStream stream)
    {
        _zeroFillGap = zeroFillGap;
        _stream = stream;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Write8(byte value)
    {
        // offset 落在流尾之前时需要回填，写完后恢复 Position 到流尾
        var offset = _positions.Take8();
        var end = (int)_stream.Length;
        if (offset == end)
        {
            _stream.WriteByte(value);
        }
        else if (offset < end)
        {
            _stream.Position = offset;
            _stream.WriteByte(value);
            _stream.Position = end;
        }
        else
        {
            var gap = offset - end;
            _stream.GetSpan(gap + 1)[gap] = value;
            _stream.Advance(gap + 1);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Write16(scoped ReadOnlySpan<byte> span)
    {
        var offset = _positions.Take16();
        var end = (int)_stream.Length;
        if (offset == end)
        {
            _stream.Write(span);
        }
        else if (offset < end)
        {
            _stream.Position = offset;
            _stream.Write(span);
            _stream.Position = end;
        }
        else
        {
            var gap = offset - end;
            span.CopyTo(_stream.GetSpan(gap + 2).Slice(gap));
            _stream.Advance(gap + 2);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Write32(uint value)
    {
        BitConverterHelper.WriteBeBytes(BeginWrite32(sizeof(uint)), value);
        EndWrite32();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Write32(scoped ReadOnlySpan<byte> span)
    {
        span.CopyTo(BeginWrite32(span.Length));
        EndWrite32();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<byte> BeginWrite32(int size)
    {
        // 跳过前面预留给 8/16-bit 回填的空洞
        var gap = _positions.Take32(size) - (int)_stream.Length;
        var paddedSize = _zeroFillGap ? DataPositionTracker.AlignedSize(size) : size;
        _advance = gap + paddedSize;
        var buffer = _stream.GetSpan(_advance).Slice(gap, paddedSize);
        if (size != paddedSize)
            buffer.Slice(size).Clear();
        return buffer.Slice(0, size);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void EndWrite32() => _stream.Advance(_advance);

    public void FinalizeData()
    {
        if (_zeroFillGap)
        {
            // 所有写入完成后，将 8/16-bit 槽位中未填满的尾部补零
            PadAt(_positions.Pos8);
            PadAt(_positions.Pos16);
        }

        _stream.Position = _stream.Length;
        PadAt((int)_stream.Length);
    }

    private void PadAt(int offset)
    {
        var padding = DataPositionTracker.AlignedSize(offset) - offset;
        if (padding == 0) return;

        _stream.Position = offset;
        _stream.GetSpan(padding).Slice(0, padding).Clear();
        _stream.Advance(padding);
    }
}