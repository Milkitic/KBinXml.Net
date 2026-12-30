using System;
using System.Runtime.CompilerServices;
using KbinXml.Net.Utils;

namespace KbinXml.Net.Internal.Writers;

internal partial struct DataWriter
{
    /// <summary>
    /// Unused api
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Obsolete]
    public void WriteS8(sbyte value)
    {
        _writeContextManager.Write8((byte)value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteU8(byte value)
    {
        _writeContextManager.Write8(value);
    }

    /// <summary>
    /// Unused api
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Obsolete]
    public void WriteS16(short value)
    {
        Span<byte> buffer = stackalloc byte[2];
        BitConverterHelper.WriteBeBytes(buffer, value);
        _writeContextManager.Write16(buffer);
    }

    /// <summary>
    /// Unused api
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Obsolete]
    public void WriteU16(ushort value)
    {
        Span<byte> buffer = stackalloc byte[2];
        BitConverterHelper.WriteBeBytes(buffer, value);
        _writeContextManager.Write16(buffer);
    }

    /// <summary>
    /// Unused api
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Obsolete]
    public void WriteS32(int value)
    {
        const int size = sizeof(int);
        var buffer = _writeContextManager.BeginWrite32(size);
        BitConverterHelper.WriteBeBytes(buffer, value);
        _writeContextManager.EndWrite32();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteU32(uint value)
    {
        _writeContextManager.Write32(value);
    }

    /// <summary>
    /// Unused api
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Obsolete]
    public void WriteS64(long value)
    {
        const int size = sizeof(long);
        var buffer = _writeContextManager.BeginWrite32(size);
        BitConverterHelper.WriteBeBytes(buffer, value);
        _writeContextManager.EndWrite32();
    }

    /// <summary>
    /// Unused api
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Obsolete]
    public void WriteU64(ulong value)
    {
        const int size = sizeof(ulong);
        var buffer = _writeContextManager.BeginWrite32(size);
        BitConverterHelper.WriteBeBytes(buffer, value);
        _writeContextManager.EndWrite32();
    }
}