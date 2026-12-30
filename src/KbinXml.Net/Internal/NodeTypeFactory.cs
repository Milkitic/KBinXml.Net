using System;
using System.Runtime.CompilerServices;
using KbinXml.Net.Internal.TypeConverters;

namespace KbinXml.Net.Internal;

internal static class NodeTypeFactory
{
    private static readonly NodeType?[] ById = new NodeType?[64];
    private const int Capacity = 256;
    private static readonly NodeType?[] ByName = new NodeType?[Capacity];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Bucket(ReadOnlySpan<char> name)
        => (name[0] * 31 + name[1] * 13 + name[name.Length - 1]) & (Capacity - 1);

    public static readonly NodeType Binary;
    public static readonly NodeType String;

    static NodeTypeFactory()
    {
        Register(2, 1, 1, "s8", S8Converter.Instance);
        Register(3, 1, 1, "u8", U8Converter.Instance);
        Register(4, 2, 1, "s16", S16Converter.Instance);
        Register(5, 2, 1, "u16", U16Converter.Instance);
        Register(6, 4, 1, "s32", S32Converter.Instance);
        Register(7, 4, 1, "u32", U32Converter.Instance);
        Register(8, 8, 1, "s64", S64Converter.Instance);
        Register(9, 8, 1, "u64", U64Converter.Instance);
        Binary = Register(new NodeType(10, 0, 0, "bin"));
        String = Register(new NodeType(11, 0, 0, "str"));
        Register(12, 4, 1, "ip4", Ip4Converter.Instance);
        Register(13, 4, 1, "time", U32Converter.Instance);
        Register(14, 4, 1, "float", FloatConverter.Instance);
        Register(15, 8, 1, "double", DoubleConverter.Instance);

        Register(16, 1, 2, "2s8", S8Converter.Instance);
        Register(17, 1, 2, "2u8", U8Converter.Instance);
        Register(18, 2, 2, "2s16", S16Converter.Instance);
        Register(19, 2, 2, "2u16", U16Converter.Instance);
        Register(20, 4, 2, "2s32", S32Converter.Instance);
        Register(21, 4, 2, "2u32", U32Converter.Instance);
        Register(22, 8, 2, "vs64", S64Converter.Instance);
        Register(23, 8, 2, "vu64", U64Converter.Instance);
        Register(24, 4, 2, "2f", FloatConverter.Instance);
        Register(25, 8, 2, "vd", DoubleConverter.Instance);

        Register(26, 1, 3, "3s8", S8Converter.Instance);
        Register(27, 1, 3, "3u8", U8Converter.Instance);
        Register(28, 2, 3, "3s16", S16Converter.Instance);
        Register(29, 2, 3, "3u16", U16Converter.Instance);
        Register(30, 4, 3, "3s32", S32Converter.Instance);
        Register(31, 4, 3, "3u32", U32Converter.Instance);
        Register(32, 8, 3, "3s64", S64Converter.Instance);
        Register(33, 8, 3, "3u64", U64Converter.Instance);
        Register(34, 4, 3, "3f", FloatConverter.Instance);
        Register(35, 8, 3, "3d", DoubleConverter.Instance);

        Register(36, 1, 4, "4s8", S8Converter.Instance);
        Register(37, 1, 4, "4u8", U8Converter.Instance);
        Register(38, 2, 4, "4s16", S16Converter.Instance);
        Register(39, 2, 4, "4u16", U16Converter.Instance);
        Register(40, 4, 4, "vs32", S32Converter.Instance);
        Register(41, 4, 4, "vu32", U32Converter.Instance);
        Register(42, 8, 4, "4s64", S64Converter.Instance);
        Register(43, 8, 4, "4u64", U64Converter.Instance);
        Register(44, 4, 4, "vf", FloatConverter.Instance);
        Register(45, 8, 4, "4d", DoubleConverter.Instance);

        Register(48, 1, 16, "vs8", S8Converter.Instance);
        Register(49, 1, 16, "vu8", U8Converter.Instance);
        Register(50, 2, 8, "vs16", S16Converter.Instance);
        Register(51, 2, 8, "vu16", U16Converter.Instance);
        Register(52, 1, 1, "bool", U8Converter.Instance);
        Register(53, 1, 2, "2b", U8Converter.Instance);
        Register(54, 1, 3, "3b", U8Converter.Instance);
        Register(55, 1, 4, "4b", U8Converter.Instance);
        Register(56, 1, 16, "vb", U8Converter.Instance);
    }

    private static void Register<T>(byte id, int size, int count, string name, T converter)
        where T : struct, ITypeConverter
        => Register(new FixedNodeType<T>(id, size, count, name, converter));

    private static NodeType Register(NodeType type)
    {
        ById[type.Id] = type;
        // 类型数量受 6 位 ID 限制，开放寻址表最多只有四分之一的槽被占用。
        var slot = Bucket(type.Name.AsSpan());
        while (ByName[slot] != null) slot = (slot + 1) & (Capacity - 1);
        ByName[slot] = type;
        return type;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static NodeType? Find(byte id) => id < ById.Length ? ById[id] : null;

    public static NodeType? Find(ReadOnlySpan<char> name)
    {
        if (name.Length < 2) return null;
        var slot = Bucket(name);
        while (ByName[slot] is { } type)
        {
            if (name.SequenceEqual(type.Name.AsSpan())) return type;
            slot = (slot + 1) & (Capacity - 1);
        }

        return null;
    }
}