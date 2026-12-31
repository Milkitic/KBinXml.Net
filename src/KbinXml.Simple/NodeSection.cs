using System.Xml.Linq;

namespace KbinXml.Simple;

/// <summary>
/// 负责 KBin「节点区」的读写。
/// <para>
/// 节点区用深度优先遍历把 XML 树拍平成一条线性指令流，每个元素按以下固定顺序写入：
/// <list type="number">
///   <item>元素自身：1 字节类型码（数组时或上 0x40）+ 元素名；若有值，同时写入数据区。</item>
///   <item>元素的普通属性（按名称字典序）：每个属性写 0x2E + 属性名，属性值作为字符串写入数据区。</item>
///   <item>递归写入所有子元素。</item>
///   <item>写入 0xFE 标记当前元素结束（相当于 XML 的闭合标签）。</item>
/// </list>
/// 整个根元素写完后，追加 0xFF 表示文档结束，再补 0x00 直到节点区总字节数为 4 的倍数。
/// </para>
/// </summary>
internal sealed class NodeSection(NodeNames names, DataSection data)
{
    // 节点区控制字节（与 KbinType 的 1..56 类型编号共用同一个字节空间）：
    //   0x2E (46)  : 属性开始（紧跟属性名；属性值按字符串存入数据区）
    //   0x40 (64)  : 数组标志位（二进制 0100_0000），与定长类型编号做按位或，表示该元素带 __count
    //   0xFE (254) : 当前元素结束（对应 XML 的 </tag>）
    //   0xFF (255) : 文档结束（后面只剩补齐 4 字节对齐用的 0x00）
    //
    // 小提示：有些实现（包括主库 KbinXml.Net）会先对读出的字节做 `& ~0x40` 去掉数组标志位，
    // 所以在那些代码里看到的结束码是 0xBE 和 0xBF；但写进文件里的原始字节始终是 0xFE 和 0xFF。
    private const byte AttributeTag = 0x2E;
    private const byte ArrayFlag = 0x40;
    private const byte ElementEndTag = 0xFE;
    private const byte DocumentEndTag = 0xFF;

    /// <summary>
    /// 从根元素出发序列化整棵 XML 树，返回已按 4 字节对齐的节点区字节数组。
    /// </summary>
    public byte[] Write(XElement root)
    {
        using var nodeStream = new MemoryStream();
        WriteElement(nodeStream, root);

        // 写完整个树后加文件结束标记，并补 0 对齐到 4 字节边界。
        nodeStream.WriteByte(DocumentEndTag);
        while (nodeStream.Length % 4 != 0)
            nodeStream.WriteByte(0);

        return nodeStream.ToArray();
    }

    private void WriteElement(Stream nodeStream, XElement element)
    {
        // __type 和 __count 是 XML 用来表达 KBin 二进制类型的元数据属性，不作为普通属性输出。
        string? typeName = (string?)element.Attribute("__type");
        int? arrayCount = (int?)element.Attribute("__count");
        KbinType type = KbinType.FromName(typeName);

        if (arrayCount != null && (!type.IsFixedWidth || arrayCount < 0))
            throw new InvalidDataException("__count 只能用于定长类型的数组，且不能为负。");

        // 1. 写元素开始标记、元素名，并把元素的值同步写进数据区。
        byte nodeCode = arrayCount != null ? (byte)(type.Id | ArrayFlag) : type.Id;
        nodeStream.WriteByte(nodeCode);
        names.Write(nodeStream, element.Name);
        data.WriteValue(element, type, arrayCount);

        // 2. 写元素的普通属性。
        // 按标准编码习惯，属性按名称的原始字符序（Ordinal）排序；属性值一律按字符串写进数据区。
        var sortedAttributes = element.Attributes()
            .OrderBy(a => a.Name.LocalName, StringComparer.Ordinal);
        foreach (XAttribute attr in sortedAttributes)
        {
            if (attr.IsNamespaceDeclaration)
                throw new InvalidDataException("KBin 不支持 XML 命名空间。");
            if (IsKbinMetadataAttribute(attr.Name))
                continue;

            nodeStream.WriteByte(AttributeTag);
            names.Write(nodeStream, attr.Name);
            data.WriteString(attr.Value);
        }

        // 3. 深度优先递归写所有子元素。
        foreach (XElement child in element.Elements())
            WriteElement(nodeStream, child);

        // 4. 闭合当前元素。
        nodeStream.WriteByte(ElementEndTag);
    }

    /// <summary>
    /// 顺序扫描节点区，借助 <c>currentElement</c> 指针还原整棵 XML 树。
    /// </summary>
    public XDocument Read(byte[] nodeBytes)
    {
        using var nodeReader = new BinaryReader(new MemoryStream(nodeBytes));

        var xml = new XDocument();
        // currentElement 指向当前正在打开的元素（类似一个隐式栈）：
        // 遇到新元素就向下走一层，遇到 0xFE 就通过 .Parent 退回上一层。
        XElement? currentElement = null;

        while (true)
        {
            byte nodeCode = nodeReader.ReadByte();

            // 文档结束：此时必须已经闭合到根元素之外，且确实读到过根元素。
            if (nodeCode == DocumentEndTag)
            {
                if (currentElement != null || xml.Root == null)
                    throw new InvalidDataException("根元素不完整。");
                return xml;
            }

            // 当前元素结束：退回父元素。
            if (nodeCode == ElementEndTag)
            {
                if (currentElement == null)
                    throw new InvalidDataException("多余的元素结束标记。");
                currentElement = currentElement.Parent;
                continue;
            }

            // 属性：挂到当前打开的元素上，属性值从数据区按字符串读出。
            if (nodeCode == AttributeTag)
            {
                if (currentElement == null)
                    throw new InvalidDataException("属性缺少所属元素。");

                string attrName = names.Read(nodeReader);
                string attrValue = data.ReadString();

                // bin 元素的 __size 已经根据实际字节长度自动生成，避免被文件里可能残留的同名属性覆盖。
                bool isRedundantBinSize = attrName == "__size"
                    && (string?)currentElement.Attribute("__type") == "bin";
                if (!isRedundantBinSize)
                    currentElement.SetAttributeValue(attrName, attrValue);
                continue;
            }

            // 普通元素或带值元素：第 6 位（0x40）表示是否为数组，清掉这一位后得到真实类型编号。
            bool isArray = (nodeCode & ArrayFlag) != 0;
            int typeId = nodeCode & ~ArrayFlag;
            KbinType type = KbinType.FromId(typeId);
            if (isArray && !type.IsFixedWidth)
                throw new InvalidDataException("只有定长类型可以是数组。");

            string elementName = names.Read(nodeReader);
            var element = new XElement(elementName);
            if (currentElement == null)
                xml.Add(element);
            else
                currentElement.Add(element);

            // 进入新元素，并立即从数据区读出它的值（顺序与编码端完全一致）。
            currentElement = element;
            data.ReadValue(element, type, isArray);
        }
    }

    private static bool IsKbinMetadataAttribute(XName attrName) =>
        attrName == "__type" || attrName == "__count" || attrName == "__size";
}
