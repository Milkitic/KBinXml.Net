using System.Text;
using System.Xml.Linq;

namespace KbinXml.Simple;

/// <summary>
/// 负责节点区里「元素名」与「属性名」的编码和解码。
/// <para>
/// KBin 对名称提供了两种存储方式（由文件头第 2 字节 0x42 / 0x45 决定）：
/// <list type="number">
///   <item>
///     <b>SixBit 压缩（0x42，默认）</b>：把常见标识符字符限制在 64 个字符的字典里，
///     每个字符只用 6 位（2^6 = 64）表示，而不是 8 位。每 4 个字符只占 3 个字节，节省 25% 空间。
///   </item>
///   <item>
///     <b>未压缩（0x45）</b>：用 1 个字节记录「标志位 + (字节数 - 1)」，后面直接跟字符编码后的原始字节。
///     支持中文、连字符（-）等任意字符，但单名称最多 64 字节。
///   </item>
/// </list>
/// </para>
/// </summary>
internal sealed class NodeNames(Encoding encoding, bool compressed)
{
    // SixBit 字符表，刚好 64 个字符（索引 0 ~ 63，正好用 6 个二进制位表示）：
    //   0..9   : '0' ~ '9'（10 个）
    //   10     : ':'      （1 个）
    //   11..36 : 'A' ~ 'Z'（26 个）
    //   37     : '_'      （1 个）
    //   38..63 : 'a' ~ 'z'（26 个）
    // 注意：不包含 '-'、'.' 以及非 ASCII 字符，遇到这些字符只能关闭压缩。
    private const string SixBitAlphabet =
        "0123456789:ABCDEFGHIJKLMNOPQRSTUVWXYZ_abcdefghijklmnopqrstuvwxyz";

    // 未压缩名称的 1 字节长度头格式：[ 0 | 1 | L5 L4 L3 L2 L1 L0 ]
    //   - 高两位固定为 01（即 0x40），用来标识未压缩长度头
    //   - 低六位（掩码 0x3F，范围 0..63）存的是「实际字节数 - 1」
    //   - 因为名称至少有 1 字节，减 1 后 6 位刚好能覆盖 1 ~ 64 字节
    private const byte UncompressedFlagBit = 0x40;
    private const byte UncompressedFlagMask = 0xC0;
    private const byte UncompressedLengthMask = 0x3F;
    private const int MaxUncompressedNameBytes = 64;

    // SixBit 压缩模式下，长度字节直接存「字符个数」（无符号 1 字节，最大 255）。
    private const int MaxSixBitNameChars = 255;

    public void Write(Stream nodeStream, XName name)
    {
        if (name.Namespace != XNamespace.None)
            throw new InvalidDataException("KBin 不支持 XML 命名空间。");

        if (compressed)
            WriteSixBitName(nodeStream, name.LocalName);
        else
            WriteUncompressedName(nodeStream, name.LocalName);
    }

    public string Read(BinaryReader nodeReader)
    {
        return compressed
            ? ReadSixBitName(nodeReader)
            : ReadUncompressedName(nodeReader);
    }

    private void WriteUncompressedName(Stream nodeStream, string localName)
    {
        byte[] nameBytes = encoding.GetBytes(localName);
        if (nameBytes.Length is 0 or > MaxUncompressedNameBytes)
            throw new InvalidDataException("未压缩名称长度必须在 1 到 64 字节之间。");

        // 高两位置为 01（0x40），低六位存「字节数 - 1」。
        // 例如名称 "r" 占 1 字节，长度头就是 0x40 | (1 - 1) = 0x40。
        byte lengthHeader = (byte)(UncompressedFlagBit | (nameBytes.Length - 1));
        nodeStream.WriteByte(lengthHeader);
        nodeStream.Write(nameBytes);
    }

    private string ReadUncompressedName(BinaryReader nodeReader)
    {
        byte lengthHeader = nodeReader.ReadByte();
        if ((lengthHeader & UncompressedFlagMask) != UncompressedFlagBit)
            throw new InvalidDataException("未压缩名称的长度标记无效。");

        int byteCount = (lengthHeader & UncompressedLengthMask) + 1;
        byte[] nameBytes = nodeReader.ReadBytes(byteCount);
        if (nameBytes.Length != byteCount)
            throw new EndOfStreamException("未压缩名称数据不完整。");

        return encoding.GetString(nameBytes);
    }

    /// <summary>
    /// SixBit 编码：为了直观展示位拼接过程，这里直接用 '0'/'1' 字符串拼出比特流。
    /// <para>
    /// 举个例子，编码单字符 "a"：
    /// 'a' 在字符表里的索引是 38 -> 6 位二进制 "100110" -> 末尾补两个 '0' 凑满 8 位 "10011000" -> 写入 0x98。
    /// （主库为了极致性能用的是位运算和查表，但结果字节完全一致。）
    /// </para>
    /// </summary>
    private static void WriteSixBitName(Stream nodeStream, string localName)
    {
        if (localName.Length > MaxSixBitNameChars)
            throw new InvalidDataException("SixBit 名称最多 255 个字符。");

        // 1. 先写字符数（注意：这里记的是字符数，不是压缩后的字节数）。
        nodeStream.WriteByte((byte)localName.Length);

        // 2. 把每个字符转换成 6 位二进制并顺次拼接。
        var bitStream = new StringBuilder(localName.Length * 6 + 7);
        foreach (char c in localName)
        {
            int index = SixBitAlphabet.IndexOf(c);
            if (index < 0)
                throw new InvalidDataException($"SixBit 无法表示 '{c}'，请使用 compressed: false。");

            bitStream.Append(Convert.ToString(index, 2).PadLeft(6, '0'));
        }

        // 3. 总位数不是 8 的倍数时，在末尾补 0 凑成整字节。
        while (bitStream.Length % 8 != 0)
            bitStream.Append('0');

        // 4. 每 8 位切成一个字节写出。
        string bits = bitStream.ToString();
        for (int i = 0; i < bits.Length; i += 8)
            nodeStream.WriteByte(Convert.ToByte(bits.Substring(i, 8), 2));
    }

    /// <summary>
    /// SixBit 解码：先算出需要读多少字节，还原成比特流后，每 6 位查一次表，丢弃末尾补的 0。
    /// </summary>
    private static string ReadSixBitName(BinaryReader nodeReader)
    {
        int charCount = nodeReader.ReadByte();
        int totalBits = charCount * 6;
        // 向上取整计算占用的字节数：ceil(totalBits / 8)。
        int byteCount = (totalBits + 7) / 8;

        var bitStream = new StringBuilder(byteCount * 8);
        for (int i = 0; i < byteCount; i++)
            bitStream.Append(Convert.ToString(nodeReader.ReadByte(), 2).PadLeft(8, '0'));

        string bits = bitStream.ToString();
        var name = new StringBuilder(charCount);
        for (int i = 0; i < totalBits; i += 6)
        {
            int index = Convert.ToInt32(bits.Substring(i, 6), 2);
            name.Append(SixBitAlphabet[index]);
        }

        return name.ToString();
    }
}
