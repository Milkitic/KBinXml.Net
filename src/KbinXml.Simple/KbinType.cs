using System.Globalization;
using System.Net;
using static System.Buffers.Binary.BinaryPrimitives;

namespace KbinXml.Simple;

/// <summary>
/// 描述 KBin 支持的一种节点数据类型，以及单个基础分量的编解码方式。
/// <para>
/// 在 XML 表示中，元素通过 <c>__type</c> 指明类型，例如 <c>u8</c>、<c>str</c>、<c>2u16</c>；
/// 在二进制节点区中，这个类型被压缩成一个 1 字节的编号 <see cref="Id"/>（范围 1 ~ 56）。
/// </para>
/// <para>
/// 向量类型可以理解成「固定个数的同类型分量打包在一起」：
/// 例如 <c>2u16</c> 的基础分量是 <c>u16</c>（2 字节），每个元素含 2 个分量，单个元素占 4 字节；
/// 如果 XML 上还带有 <c>__count="3"</c>，则一共有 3 × 2 = 6 个 <c>u16</c> 数值。
/// </para>
/// </summary>
/// <param name="Id">节点区里写入的 1 字节类型编号。</param>
/// <param name="XmlName">XML 中 <c>__type</c> 属性的字符串名；普通容器节点（Id = 1）没有 <c>__type</c>，为 <c>null</c>。</param>
/// <param name="ScalarType">单个分量的基础标量类型（例如 <c>u16</c>、<c>float</c>）；非数值类型（普通节点/bin/str）为空串。</param>
/// <param name="ComponentBytes">单个分量的字节宽度（1 / 2 / 4 / 8）；非定长类型为 0。</param>
/// <param name="ComponentCount">单个元素包含的分量个数（标量为 1，向量为 2 / 3 / 4 / 8 / 16）。</param>
internal sealed record KbinType(byte Id, string? XmlName, string ScalarType, int ComponentBytes, int ComponentCount)
{
    /// <summary>普通容器节点的类型编号（没有文本值，只承载属性或子元素）。</summary>
    public const byte ContainerId = 1;

    /// <summary>单个元素的总字节数（例如 3s16 为 2 × 3 = 6 字节）。非定长类型为 0。</summary>
    public int ItemBytes => ComponentBytes * ComponentCount;

    /// <summary>是否为定长数值/布尔/IP 类型（只有定长类型允许使用 <c>__count</c> 构成数组）。</summary>
    public bool IsFixedWidth => ComponentBytes > 0;

    public static KbinType FromName(string? xmlName) =>
        Types.SingleOrDefault(t => t.XmlName == xmlName)
        ?? throw new InvalidDataException($"未知的 __type：{xmlName}。");

    public static KbinType FromId(int id) =>
        Types.SingleOrDefault(t => t.Id == id)
        ?? throw new InvalidDataException($"未知的节点类型 0x{id:X2}。");

    /// <summary>
    /// 将 XML 文本里的单个分量（例如 "-12"、"0xFF"、"192.168.1.2"）编码为大端字节。
    /// </summary>
    public byte[] EncodeScalar(string text)
    {
        CultureInfo culture = CultureInfo.InvariantCulture;
        NumberStyles intStyle = NumberStyles.Integer;

        // 部分工具生成的无符号整数会写成十六进制（如 "0xFF" 或 VB 风格的 "&HFF"）。
        // .NET 的 HexNumber 不认识前缀，所以需要先截掉前两个字符。
        bool isUnsignedInt = ScalarType.StartsWith('u');
        bool hasHexPrefix = text.StartsWith("0x") || text.StartsWith("&H");
        if (isUnsignedInt && hasHexPrefix)
        {
            text = text[2..];
            intStyle = NumberStyles.HexNumber;
        }

        // KBin 所有多字节数值都按大端序（高位字节在前）存储。
        byte[] bytes = new byte[ComponentBytes];
        switch (ScalarType)
        {
            case "s8":
                bytes[0] = (byte)sbyte.Parse(text, culture);
                break;
            case "u8":
                bytes[0] = byte.Parse(text, intStyle, culture);
                break;
            case "s16":
                WriteInt16BigEndian(bytes, short.Parse(text, culture));
                break;
            case "u16":
                WriteUInt16BigEndian(bytes, ushort.Parse(text, intStyle, culture));
                break;
            case "s32":
                WriteInt32BigEndian(bytes, int.Parse(text, culture));
                break;
            case "u32":
                WriteUInt32BigEndian(bytes, uint.Parse(text, intStyle, culture));
                break;
            case "s64":
                WriteInt64BigEndian(bytes, long.Parse(text, culture));
                break;
            case "u64":
                WriteUInt64BigEndian(bytes, ulong.Parse(text, intStyle, culture));
                break;
            case "float":
                WriteSingleBigEndian(bytes, float.Parse(text, culture));
                break;
            case "double":
                WriteDoubleBigEndian(bytes, double.Parse(text, culture));
                break;
            case "ip4":
                // IPv4 的 GetAddressBytes() 本身就是网络字节序（大端），4 字节依次对应点分十进制的四段。
                bytes = IPAddress.Parse(text).GetAddressBytes();
                if (bytes.Length != 4)
                    throw new FormatException("需要 IPv4 地址。");
                break;
            default:
                throw new InvalidDataException($"无法按标量编码类型：{ScalarType}");
        }

        return bytes;
    }

    /// <summary>
    /// 将单个分量的大端字节解码回 XML 文本表示。
    /// </summary>
    public string DecodeScalar(byte[] bytes)
    {
        CultureInfo culture = CultureInfo.InvariantCulture;
        return ScalarType switch
        {
            "s8" => ((sbyte)bytes[0]).ToString(culture),
            "u8" => bytes[0].ToString(culture),
            "s16" => ReadInt16BigEndian(bytes).ToString(culture),
            "u16" => ReadUInt16BigEndian(bytes).ToString(culture),
            "s32" => ReadInt32BigEndian(bytes).ToString(culture),
            "u32" => ReadUInt32BigEndian(bytes).ToString(culture),
            "s64" => ReadInt64BigEndian(bytes).ToString(culture),
            "u64" => ReadUInt64BigEndian(bytes).ToString(culture),
            // 按 Konami 官方格式惯例，浮点数固定输出 6 位小数。
            "float" => ReadSingleBigEndian(bytes).ToString("0.000000", culture),
            "double" => ReadDoubleBigEndian(bytes).ToString("0.000000", culture),
            "ip4" => new IPAddress(bytes).ToString(),
            _ => throw new InvalidDataException($"无法按标量解码类型：{ScalarType}")
        };
    }

    // KBin 官方类型映射表。
    // 规律提示：
    //   - 1      : 普通容器节点（无值）
    //   - 2..15  : 1 分量基础类型（整数、bin、str、ip4、time、float、double）
    //   - 16..25 : 2 分量向量
    //   - 26..35 : 3 分量向量
    //   - 36..45 : 4 分量向量
    //   - 46     : 跳过！0x2E 被节点区用作「属性标记」
    //   - 47     : 协议未使用的空位
    //   - 48..51 : 其余 16 字节向量
    //   - 52..56 : 布尔类型及其向量（底层按 u8 存储，值为 0 或 1）
    //   - 所有以 v 开头的类型（vs8/vu8/vs16/vu16/vs32/vu32/vs64/vu64/vf/vd/vb）总宽都是 16 字节（128 位向量）。
    private static readonly KbinType[] Types =
    [
        // --- 普通节点与标量 / 变长类型（1 ~ 15）---
        new(ContainerId, null, "", 0, 0),
        new(2,  "s8",     "s8",     1, 1),
        new(3,  "u8",     "u8",     1, 1),
        new(4,  "s16",    "s16",    2, 1),
        new(5,  "u16",    "u16",    2, 1),
        new(6,  "s32",    "s32",    4, 1),
        new(7,  "u32",    "u32",    4, 1),
        new(8,  "s64",    "s64",    8, 1),
        new(9,  "u64",    "u64",    8, 1),
        new(10, "bin",    "",       0, 0), // 原始二进制，XML 中用十六进制字符串 + __size 表示
        new(11, "str",    "",       0, 0), // 以 '\0' 结尾的编码字符串
        new(12, "ip4",    "ip4",    4, 1), // IPv4 地址（4 字节大端）
        new(13, "time",   "u32",    4, 1), // Unix 时间戳（无符号 32 位秒数）
        new(14, "float",  "float",  4, 1),
        new(15, "double", "double", 8, 1),

        // --- 2 分量向量（16 ~ 25）---
        new(16, "2s8",  "s8",     1, 2),
        new(17, "2u8",  "u8",     1, 2),
        new(18, "2s16", "s16",    2, 2),
        new(19, "2u16", "u16",    2, 2),
        new(20, "2s32", "s32",    4, 2),
        new(21, "2u32", "u32",    4, 2),
        new(22, "vs64", "s64",    8, 2), // 2 × 8 = 16 字节
        new(23, "vu64", "u64",    8, 2), // 2 × 8 = 16 字节
        new(24, "2f",   "float",  4, 2),
        new(25, "vd",   "double", 8, 2), // 2 × 8 = 16 字节

        // --- 3 分量向量（26 ~ 35）---
        new(26, "3s8",  "s8",     1, 3),
        new(27, "3u8",  "u8",     1, 3),
        new(28, "3s16", "s16",    2, 3),
        new(29, "3u16", "u16",    2, 3),
        new(30, "3s32", "s32",    4, 3),
        new(31, "3u32", "u32",    4, 3),
        new(32, "3s64", "s64",    8, 3),
        new(33, "3u64", "u64",    8, 3),
        new(34, "3f",   "float",  4, 3),
        new(35, "3d",   "double", 8, 3),

        // --- 4 分量向量（36 ~ 45）---
        new(36, "4s8",  "s8",     1, 4),
        new(37, "4u8",  "u8",     1, 4),
        new(38, "4s16", "s16",    2, 4),
        new(39, "4u16", "u16",    2, 4),
        new(40, "vs32", "s32",    4, 4), // 4 × 4 = 16 字节
        new(41, "vu32", "u32",    4, 4), // 4 × 4 = 16 字节
        new(42, "4s64", "s64",    8, 4),
        new(43, "4u64", "u64",    8, 4),
        new(44, "vf",   "float",  4, 4), // 4 × 4 = 16 字节
        new(45, "4d",   "double", 8, 4),

        // --- 46 (0x2E) 是属性标记，47 未使用 ---

        // --- 其余 16 字节向量（48 ~ 51）与布尔类型（52 ~ 56）---
        new(48, "vs8",  "s8", 1, 16), // 16 × 1 = 16 字节
        new(49, "vu8",  "u8", 1, 16), // 16 × 1 = 16 字节
        new(50, "vs16", "s16", 2, 8), //  8 × 2 = 16 字节
        new(51, "vu16", "u16", 2, 8), //  8 × 2 = 16 字节
        new(52, "bool", "u8", 1, 1),
        new(53, "2b",   "u8", 1, 2),
        new(54, "3b",   "u8", 1, 3),
        new(55, "4b",   "u8", 1, 4),
        new(56, "vb",   "u8", 1, 16)  // 16 × 1 = 16 字节
    ];
}
