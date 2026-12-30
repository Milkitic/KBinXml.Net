using System;
using System.Runtime.CompilerServices;
using KbinXml.Net.Utils;
using Microsoft.IO;

namespace KbinXml.Net.Internal.Writers;

internal struct WriteContextManager
{
    private readonly bool _zeroFillGap;
    private SectionBuffer _buffer;
    private DataPositionTracker _positions;
    private int _lastEnd;

    public WriteContextManager(bool zeroFillGap, RecyclableMemoryStream? stream)
    {
        _zeroFillGap = zeroFillGap;
        if (stream != null) _buffer = new SectionBuffer(stream);
    }

    public void Dispose(bool ownsStream) => _buffer.Dispose(ownsStream);

    public RecyclableMemoryStream Commit() => _buffer.Commit();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Write8(byte value)
    {
        WriteSmall(_positions.Take8(), stackalloc byte[] { value });
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Write16(scoped ReadOnlySpan<byte> span)
    {
        WriteSmall(_positions.Take16(), span);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WriteSmall(int offset, scoped ReadOnlySpan<byte> value)
    {
        if ((offset & 3) == 0)
        {
            // 一次预留完整槽位，后续小整数按游标回填。
            var slot = _buffer.Reserve(4);
            if (_zeroFillGap) slot.Clear();
            value.CopyTo(slot);
        }
        else
        {
            _buffer.Patch(offset, value);
        }

        if (!_zeroFillGap) _lastEnd = Math.Max(_lastEnd, offset + value.Length);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Write32(uint value)
    {
        BitConverterHelper.WriteBeBytes(Reserve32(sizeof(uint)), value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Write32(scoped ReadOnlySpan<byte> span)
    {
        span.CopyTo(Reserve32(span.Length));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<byte> Reserve32(int size)
    {
        var offset = _positions.Take32(size);
        var buffer = _buffer.Reserve(_positions.Pos32 - offset);
        if (!_zeroFillGap)
            _lastEnd = offset + size;
        else if (size != buffer.Length)
            buffer.Slice(size).Clear();
        return buffer.Slice(0, size);
    }

    public WrittenSection FinalizeData()
    {
        // 即使允许跳过内部空隙，末尾仍然需要补零。
        if (!_zeroFillGap && _lastEnd < _buffer.Length)
        {
            Span<byte> padding = stackalloc byte[3];
            padding.Clear();
            _buffer.Patch(_lastEnd, padding.Slice(0, _buffer.Length - _lastEnd));
        }

        return _buffer.Finish();
    }
}