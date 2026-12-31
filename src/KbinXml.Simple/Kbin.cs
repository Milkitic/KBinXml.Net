using System.Text;
using System.Xml.Linq;
using static System.Buffers.Binary.BinaryPrimitives;

namespace KbinXml.Simple;

/// <summary>
/// Konami KBin（二进制 XML）格式的简化版编解码入口。
/// <para>
/// 一个完整的 KBin 文件从头到尾由五段组成，所有长度和多字节数值均采用大端序（Big-Endian）：
/// <code>
/// ┌──────────────┬──────────────┬────────────────────┬──────────────┬────────────────────┐
/// │ 4 字节文件头 │ 4 字节长度   │ 节点区（4 字节对齐）│ 4 字节长度   │ 数据区（4 字节对齐）│
/// └──────────────┴──────────────┴────────────────────┴──────────────┴────────────────────┘
/// </code>
/// 编解码的核心思路是「结构与数据分离」：
/// 节点区按前序深度优先遍历记录 XML 的骨架（标签类型、名称、属性标记、结束标记），
/// 数据区则按完全相同的遍历顺序存放对应的数值和字符串。
/// 因为读写双方遵循同一套遍历顺序和 4 字节对齐规则，所以节点区里不需要额外保存指向数据区的偏移量。
/// </para>
/// </summary>
public static class Kbin
{
    // 文件头固定 4 字节的含义：
    //   [0] 魔数：固定为 0xA0，用来识别这是一个 KBin 文件
    //   [1] 压缩标志：0x42（ASCII 'B'）表示节点/属性名使用 SixBit 压缩；0x45（ASCII 'E'）表示不压缩
    //   [2] 文本编码编号：决定字符串、属性值和未压缩名称所使用的字符集（默认 0xA0 = UTF-8）
    //   [3] 编码校验字节：等于 [2] 按位取反（~encodingId），用来做最基本的文件头防错校验
    private const byte MagicSignature = 0xA0;
    private const byte FlagCompressed = 0x42;
    private const byte FlagUncompressed = 0x45;

    private const int HeaderSize = 4;
    private const int SectionLengthSize = 4;

    // 即使节点区和数据区都为空，文件也至少包含：4 字节文件头 + 4 字节节点区长度 + 4 字节数据区长度 = 12 字节。
    private const int MinFileSize = HeaderSize + SectionLengthSize * 2;

    /// <summary>
    /// 将 <see cref="XDocument"/> 编码为 KBin 二进制字节数组。
    /// </summary>
    /// <param name="xml">待编码的 XML 文档（必须包含根元素）。</param>
    /// <param name="encodingId">
    /// 字符编码编号：0x00/0x40 = Latin-1，0x20 = ASCII，0x60 = EUC-JP，0x80 = Shift-JIS，0xA0 = UTF-8（默认）。
    /// </param>
    /// <param name="compressed">
    /// 是否对元素名和属性名启用 SixBit 压缩（默认开启）。
    /// 如果名称包含中文或连字符等 SixBit 字符表以外的字符，请传入 <c>false</c>。
    /// </param>
    public static byte[] Encode(XDocument xml, byte encodingId = 0xA0, bool compressed = true)
    {
        Encoding encoding = GetEncoding(encodingId);
        var names = new NodeNames(encoding, compressed);
        using var dataStream = new MemoryStream();
        var dataSection = new DataSection(dataStream, encoding);
        var nodeSection = new NodeSection(names, dataSection);

        // 第一步：从根节点开始递归遍历 XML。
        // 遍历过程中，节点区写骨架和名称，数据区同步按相同顺序写入值和属性文本。
        XElement root = xml.Root ?? throw new InvalidDataException("缺少根元素。");
        byte[] nodeBytes = nodeSection.Write(root);
        byte[] dataBytes = dataStream.ToArray();

        // 第二步：两个区都生成完毕后，就能拿到它们的最终长度（已包含末尾的 4 字节对齐补零），
        // 再按「文件头 + 节点区长度 + 节点区 + 数据区长度 + 数据区」拼成完整文件。
        using var file = new MemoryStream();
        file.WriteByte(MagicSignature);
        file.WriteByte(compressed ? FlagCompressed : FlagUncompressed);
        file.WriteByte(encodingId);
        file.WriteByte((byte)~encodingId);

        WriteInt32BigEndianTo(file, nodeBytes.Length);
        file.Write(nodeBytes);

        WriteInt32BigEndianTo(file, dataBytes.Length);
        file.Write(dataBytes);

        return file.ToArray();
    }

    /// <summary>
    /// 将 KBin 二进制字节数组解码回 <see cref="XDocument"/>。
    /// </summary>
    public static XDocument Decode(byte[] file)
    {
        // 第一步：解析并校验 4 字节文件头。
        if (file.Length < MinFileSize)
            throw new InvalidDataException("KBin 文件头无效。");

        byte signature = file[0];
        byte compressFlag = file[1];
        byte encodingId = file[2];
        byte encodingChecksum = file[3];

        bool isValidHeader = signature == MagicSignature
            && (compressFlag == FlagCompressed || compressFlag == FlagUncompressed)
            && encodingChecksum == (byte)~encodingId;
        if (!isValidHeader)
            throw new InvalidDataException("KBin 文件头无效。");

        bool compressed = compressFlag == FlagCompressed;
        Encoding encoding = GetEncoding(encodingId);

        // 第二步：按大端长度字段定位并切出「节点区」和「数据区」。
        //   [0 .. 4)                              文件头
        //   [4 .. 8)                              节点区长度（nodeLength）
        //   [8 .. 8 + nodeLength)                 节点区正文
        //   [8 + nodeLength .. 12 + nodeLength)   数据区长度（dataLength）
        //   [12 + nodeLength .. 文件末尾)          数据区正文
        int nodeLengthOffset = HeaderSize;
        int nodeStart = nodeLengthOffset + SectionLengthSize;
        int nodeLength = ReadInt32BigEndian(file.AsSpan(nodeLengthOffset));
        if (nodeLength < 0 || nodeLength > file.Length - MinFileSize)
            throw new InvalidDataException("节点区长度无效。");

        int dataLengthOffset = nodeStart + nodeLength;
        int dataStart = dataLengthOffset + SectionLengthSize;
        int dataLength = ReadInt32BigEndian(file.AsSpan(dataLengthOffset));
        if (dataLength != file.Length - dataStart)
            throw new InvalidDataException("数据区长度无效。");

        byte[] nodeBytes = file[nodeStart..dataLengthOffset];
        byte[] dataBytes = file[dataStart..];

        // 第三步：顺序扫描节点区，每遇到带值元素或属性，就按约定规则从数据区取出对应的值。
        var names = new NodeNames(encoding, compressed);
        using var dataStream = new MemoryStream(dataBytes);
        var dataSection = new DataSection(dataStream, encoding);
        var nodeSection = new NodeSection(names, dataSection);

        XDocument xml = nodeSection.Read(nodeBytes);
        xml.Declaration = new XDeclaration("1.0", encoding.WebName, null);
        return xml;
    }

    /// <summary>
    /// 按大端序向流中写入一个 32 位整数（最高字节在前）。
    /// </summary>
    internal static void WriteInt32BigEndianTo(Stream stream, int value)
    {
        byte[] buffer = new byte[4];
        WriteInt32BigEndian(buffer, value);
        stream.Write(buffer);
    }

    private static Encoding GetEncoding(byte encodingId) => encodingId switch
    {
        // KBin 协议中 0x00（未指定/None）与 0x40 都按 ISO-8859-1（Latin-1）处理。
        0x00 or 0x40 => Encoding.Latin1,
        0x20 => Encoding.ASCII,
        // .NET Core / .NET 5+ 默认只内置了基础编码，EUC-JP 和 Shift-JIS 需要通过 CodePagesEncodingProvider 获取。
        0x60 => CodePagesEncodingProvider.Instance.GetEncoding("euc-jp")!,
        0x80 => CodePagesEncodingProvider.Instance.GetEncoding("shift_jis")!,
        0xA0 => Encoding.UTF8,
        _ => throw new InvalidDataException($"未知的编码编号 0x{encodingId:X2}。")
    };
}
