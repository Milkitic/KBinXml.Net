using System.Text;
using System.Xml.Linq;
using static System.Buffers.Binary.BinaryPrimitives;

namespace KbinXml.Simple;

/// <summary>
/// 负责 KBin「数据区」的读写与 4 字节对齐分配。
/// <para>
/// 数据区最特别的地方在于<b>小值拼块（Packing）规则</b>：
/// KBin 数据区整体按 4 字节块对齐，但为了避免大量 1 字节（如 u8、bool）或 2 字节（如 u16、2u8）的小值
/// 各自白白浪费掉 3 或 2 个填充字节，协议专门维护了两个 4 字节拼装槽：
/// <list type="bullet">
///   <item><b>1 字节拼装块</b>：最多拼入 4 个 1 字节定长值，填满后才向末尾申请新的 4 字节块。</item>
///   <item><b>2 字节拼装块</b>：最多拼入 2 个 2 字节定长值，填满后才向末尾申请新的 4 字节块。</item>
///   <item><b>其他所有数据</b>（3 字节及以上的定长值，以及所有带 4 字节长度前缀的字符串/二进制/数组）：
///   直接从末尾申请连续空间，并把末尾向上补 0 对齐到 4 字节。</item>
/// </list>
/// 举个经典例子：依次写入 <c>u8(1)</c>、<c>u32(2)</c>、<c>u8(3)</c>：
/// <list type="number">
///   <item><c>u8(1)</c> 申请第一个 4 字节块（偏移 0..3），放在偏移 0，该块还剩 3 字节空位；末尾推进到 4。</item>
///   <item><c>u32(2)</c> 占 4 字节，从末尾偏移 4 开始放（偏移 4..7）；末尾推进到 8。</item>
///   <item><c>u8(3)</c> 发现 1 字节拼装块还有空位，于是回头填进偏移 1！</item>
/// </list>
/// 最终数据区字节为 <c>01 03 00 00 | 00 00 00 02</c>——3 排在了 2 前面。
/// 编码和解码都走完全相同的 <see cref="AllocateOffset"/> 逻辑，所以读写偏移天然一一对应。
/// </para>
/// </summary>
internal sealed class DataSection(MemoryStream dataStream, Encoding encoding)
{
    private const int BlockSize = 4;

    // 下一个尚未分配的 4 字节块起点（始终是 4 的倍数），同时也是数据区当前的总长度。
    private int _nextBlockOffset;

    // 1 字节定长值专用的 4 字节拼装块状态：当前偏移 + 该块还剩多少字节空位（0 表示尚未申请或已填满）。
    private int _oneByteCursor;
    private int _oneByteRemaining;

    // 2 字节定长值专用的 4 字节拼装块状态：当前偏移 + 该块还剩多少字节空位（0 表示尚未申请或已填满）。
    private int _twoByteCursor;
    private int _twoByteRemaining;

    public void WriteValue(XElement element, KbinType type, int? arrayCount)
    {
        // 注意：XElement.Value 会把所有子孙节点的文本都拼进来，
        // 这里只取直接挂在当前元素下的 XText，避免误把子元素的文本当成父元素的值。
        string text = string.Concat(element.Nodes().OfType<XText>().Select(t => t.Value));

        switch (type.XmlName)
        {
            case null:
                // 普通容器节点（Id = 1）不应该携带非空白文本。
                if (!string.IsNullOrWhiteSpace(text))
                    throw new InvalidDataException($"元素 {element.Name} 的文本需要指定 __type。");
                break;

            case "str":
                WriteString(text);
                break;

            case "bin":
                // 二进制数据在 XML 中以十六进制字符串表示，写入数据区时带 4 字节长度前缀。
                WriteLengthPrefixedBytes(Convert.FromHexString(text));
                break;

            default:
                // 定长数值/向量/布尔/IP：按空白字符拆出每个分量，逐个编码成大端字节。
                string[] tokens = text.Split(Array.Empty<char>(), StringSplitOptions.RemoveEmptyEntries);
                int itemCount = arrayCount ?? 1;
                int expectedScalarCount = checked(itemCount * type.ComponentCount);
                if (tokens.Length != expectedScalarCount)
                    throw new InvalidDataException($"{element.Name} 的数值个数与 __type、__count 不符。");

                var payload = new List<byte>(checked(itemCount * type.ItemBytes));
                foreach (string token in tokens)
                    payload.AddRange(type.EncodeScalar(token));

                // 单个定长值不写长度（可能进入 1/2 字节拼装块）；
                // 数组（带有 __count）前面必须写 4 字节总字节数，且整体单独占块、不参与小值拼块。
                if (arrayCount != null)
                    WriteLengthPrefixedBytes(payload.ToArray());
                else
                    WriteFixedBytes(payload.ToArray());
                break;
        }
    }

    public void ReadValue(XElement element, KbinType type, bool isArray)
    {
        // 普通容器节点在数据区不占任何字节。
        if (type.Id == KbinType.ContainerId)
            return;

        element.SetAttributeValue("__type", type.XmlName);

        if (type.XmlName == "str")
        {
            element.Value = ReadString();
            return;
        }

        if (type.XmlName == "bin")
        {
            byte[] rawBytes = ReadLengthPrefixedBytes();
            element.SetAttributeValue("__size", rawBytes.Length);
            element.Value = Convert.ToHexString(rawBytes).ToLowerInvariant();
            return;
        }

        // 定长数值/向量/布尔/IP：
        // 单个元素长度固定为 type.ItemBytes；数组则先从数据区读出总字节数，再除以单个元素长度算出 __count。
        int itemBytes = type.ItemBytes;
        byte[] bytes = isArray ? ReadLengthPrefixedBytes() : ReadFixedBytes(itemBytes);
        if (bytes.Length % itemBytes != 0)
            throw new InvalidDataException("数组长度不是元素大小的整数倍。");
        if (isArray)
            element.SetAttributeValue("__count", bytes.Length / itemBytes);

        var values = new List<string>(bytes.Length / type.ComponentBytes);
        for (int offset = 0; offset < bytes.Length; offset += type.ComponentBytes)
        {
            byte[] scalarBytes = bytes[offset..(offset + type.ComponentBytes)];
            values.Add(type.DecodeScalar(scalarBytes));
        }

        element.Value = string.Join(" ", values);
    }

    /// <summary>
    /// 写入字符串：按文件头编码转成字节并在末尾追加 '\0'，再带 4 字节长度前缀写入数据区。
    /// 注意：长度字段包含末尾的 '\0'（例如空字符串 "" 的长度是 1，内容是 0x00）。
    /// </summary>
    public void WriteString(string text)
    {
        byte[] encoded = encoding.GetBytes(text + "\0");
        WriteLengthPrefixedBytes(encoded);
    }

    /// <summary>
    /// 读取字符串：读出变长字节并校验末尾的 '\0'，去掉 '\0' 后按文件头编码解码。
    /// </summary>
    public string ReadString()
    {
        byte[] bytes = ReadLengthPrefixedBytes();
        if (bytes.Length == 0 || bytes[^1] != 0)
            throw new InvalidDataException("字符串缺少结尾的 0。");

        return encoding.GetString(bytes, 0, bytes.Length - 1);
    }

    /// <summary>
    /// 写入单个定长值（无长度前缀）。若大小为 1 或 2 字节，会自动拼入对应的小值块。
    /// </summary>
    private void WriteFixedBytes(byte[] bytes)
    {
        int offset = AllocateOffset(bytes.Length);
        // SetLength 会把扩展出来但还没写到的对齐空位自动清零。
        dataStream.SetLength(_nextBlockOffset);
        dataStream.Position = offset;
        dataStream.Write(bytes);
    }

    /// <summary>
    /// 写入变长数据（字符串、二进制、数组）：先写 4 字节大端内容长度，紧接着写内容本体。
    /// 总占位为「4 + 内容长度」，始终 >= 4，因此不会进入 1/2 字节拼装块，而是独立对齐。
    /// </summary>
    private void WriteLengthPrefixedBytes(byte[] content)
    {
        int totalBytes = 4 + content.Length;
        int offset = AllocateOffset(totalBytes);
        dataStream.SetLength(_nextBlockOffset);
        dataStream.Position = offset;
        Kbin.WriteInt32BigEndianTo(dataStream, content.Length);
        dataStream.Write(content);
    }

    /// <summary>
    /// 按固定字节数读取单个定长值（自动复用与写入端一致的 1/2 字节拼装块定位规则）。
    /// </summary>
    private byte[] ReadFixedBytes(int byteCount)
    {
        int offset = AllocateOffset(byteCount);
        dataStream.Position = offset;

        byte[] bytes = new byte[byteCount];
        dataStream.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>
    /// 读取变长数据（字符串、二进制、数组）：从当前末尾块读取 4 字节长度，再读取对应长度的内容。
    /// </summary>
    private byte[] ReadLengthPrefixedBytes()
    {
        // 变长数据总是紧跟在 _nextBlockOffset 开始的新块里。
        dataStream.Position = _nextBlockOffset;
        byte[] lengthPrefix = new byte[4];
        dataStream.ReadExactly(lengthPrefix);

        int contentLength = ReadInt32BigEndian(lengthPrefix);
        if (contentLength < 0 || contentLength > dataStream.Length - dataStream.Position)
            throw new InvalidDataException("值长度无效。");

        // 推进块分配器，把「4 字节长度 + 内容 + 末尾对齐补零」整体计入已占空间。
        // 注意：AllocateOffset 只更新偏移游标，不改变 dataStream.Position，
        // 所以紧接着的 ReadExactly 会正好从长度字段之后开始读取内容。
        AllocateOffset(4 + contentLength);

        byte[] content = new byte[contentLength];
        dataStream.ReadExactly(content);
        return content;
    }

    /// <summary>
    /// 根据本次数据的总字节数，计算它应当存放（或读取）的起始偏移，并更新内部块游标。
    /// <para>
    /// 特别注意：拼块只看「单个定长值的总字节数」，不看类型名。
    /// 比如 <c>2u8</c>（两个 1 字节）总宽是 2 字节，会和 <c>u16</c> 共用同一个 2 字节拼装块；
    /// 而 <c>3u8</c> 总宽是 3 字节，既不是 1 也不是 2，会直接申请一个新的 4 字节块。
    /// </para>
    /// </summary>
    private int AllocateOffset(int size)
    {
        if (size == 1)
            return AllocateFromPackingBlock(ref _oneByteCursor, ref _oneByteRemaining, 1);

        if (size == 2)
            return AllocateFromPackingBlock(ref _twoByteCursor, ref _twoByteRemaining, 2);

        int startOffset = _nextBlockOffset;
        _nextBlockOffset = AlignUpTo4(_nextBlockOffset + size);
        return startOffset;
    }

    private int AllocateFromPackingBlock(ref int cursor, ref int remaining, int valueSize)
    {
        // 拼装块还没申请，或者之前的 4 字节已经塞满 -> 从末尾新切一块 4 字节出来。
        if (remaining == 0)
        {
            cursor = _nextBlockOffset;
            _nextBlockOffset += BlockSize;
            remaining = BlockSize;
        }

        int offset = cursor;
        cursor += valueSize;
        remaining -= valueSize;
        return offset;
    }

    private static int AlignUpTo4(int offset)
    {
        while (offset % BlockSize != 0)
            offset++;
        return offset;
    }
}
