using System;
using System.Runtime.CompilerServices;

namespace KbinXml.Net.Internal.Writers;

internal ref partial struct WriteContextManager
{
    public void Write16(scoped ReadOnlySpan<byte> span)
    {
        var position = _tracker.Take16();

        _currentWriteSize = span.Length;
        var streamPositionShift = ComputePositionShift(position);

        if (streamPositionShift == 0)
        {
            WriteCoreAppend(span);
        }
        else if (streamPositionShift < 0)
        {
            WriteCoreAt(span, position);
        }
        else
        {
            WriteCoreWithGap(span, streamPositionShift, _currentWriteSize);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<byte> BeginWrite16(int size)
    {
        var position = _tracker.Take16();

        _currentWriteSize = size;
        _streamPositionShift = ComputePositionShift(position);
        if (_streamPositionShift < 0)
        {
            return AllocateWriteBufferWithSeek(position);
        }

        return AllocateWriteBuffer();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void EndWrite16()
    {
        _stream.Advance(_advanceHint);
        if (_streamPositionShift < 0) _stream.Position = _savedStreamPosition;
    }
}