using System;
using System.Runtime.CompilerServices;
using KbinXml.Net.Utils;

namespace KbinXml.Net.Internal.Writers;

internal partial struct NodeWriter : IKBinWriter, IDisposable
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteByte(byte singleByte)
    {
        _buffer.Reserve(1)[0] = singleByte;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteBytes(scoped ReadOnlySpan<byte> buffer)
    {
        buffer.CopyTo(_buffer.Reserve(buffer.Length));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteS8(sbyte value)
    {
        WriteByte((byte)value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteU8(byte value)
    {
        WriteByte(value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteS16(short value)
    {
        const int size = sizeof(short);
        BitConverterHelper.WriteBeBytes(_buffer.Reserve(size), value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteU16(ushort value)
    {
        const int size = sizeof(ushort);
        BitConverterHelper.WriteBeBytes(_buffer.Reserve(size), value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteS32(int value)
    {
        const int size = sizeof(int);
        BitConverterHelper.WriteBeBytes(_buffer.Reserve(size), value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteU32(uint value)
    {
        const int size = sizeof(uint);
        BitConverterHelper.WriteBeBytes(_buffer.Reserve(size), value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteS64(long value)
    {
        const int size = sizeof(long);
        BitConverterHelper.WriteBeBytes(_buffer.Reserve(size), value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteU64(ulong value)
    {
        const int size = sizeof(ulong);
        BitConverterHelper.WriteBeBytes(_buffer.Reserve(size), value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Pad()
    {
        _buffer.Reserve((-_buffer.Length) & 3).Clear();
    }
}