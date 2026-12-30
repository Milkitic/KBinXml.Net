using System;
using System.Runtime.CompilerServices;

namespace KbinXml.Net.Internal.Writers;

internal ref partial struct WriteContextManager
{
    public void Write8(byte value)
    {
        var position = _tracker.Take8();

        _currentWriteSize = 1;
        var streamPositionShift = ComputePositionShift(position);

        if (streamPositionShift == 0)
        {
            WriteCoreAppend(value);
        }
        else if (streamPositionShift < 0)
        {
            WriteCoreAt(value, position);
        }
        else
        {
            WriteCoreWithGap(value, streamPositionShift, _currentWriteSize);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<byte> BeginWrite8(int size)
    {
        var position = _tracker.Take8();

        _currentWriteSize = size;
        _streamPositionShift = ComputePositionShift(position);
        if (_streamPositionShift < 0)
        {
            return AllocateWriteBufferWithSeek(position);
        }

        return AllocateWriteBuffer();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void EndWrite8()
    {
        _stream.Advance(_advanceHint);
        if (_streamPositionShift < 0) _stream.Position = _savedStreamPosition;
    }
}