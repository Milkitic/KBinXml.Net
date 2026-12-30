using System.Runtime.CompilerServices;

namespace KbinXml.Net.Internal;

internal ref struct DataPositionTracker
{
    public int Pos32;
    public int Pos16;
    public int Pos8;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Take8() => TakeSmall(ref Pos8, 1);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Take16() => TakeSmall(ref Pos16, 2);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int TakeSmall(ref int cursor, int size)
    {
        // 8-bit 和 16-bit 各自维护 4 字节槽位，用完后从 Pos32 分配新块
        if ((cursor & 3) == 0)
        {
            cursor = Pos32;
            Pos32 += 4;
        }

        var offset = cursor;
        cursor += size;
        return offset;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Take32(int size)
    {
        var offset = Pos32;
        Pos32 += AlignedSize(size);
        return offset;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int AlignedSize(int size) => (size + 3) & ~3;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Align32()
    {
        Pos32 = AlignedSize(Pos32);
        Realign16_8();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Realign16_8()
    {
        if ((Pos8 & 3) == 0) Pos8 = Pos32;
        if ((Pos16 & 3) == 0) Pos16 = Pos32;
    }
}