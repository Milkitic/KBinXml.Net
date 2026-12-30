using System;
using System.Xml;
using System.Xml.Linq;

namespace KbinXml.Net;

public static partial class KbinConverter
{
    // XContainer.WriteTo 直接传递字符串。访问 XElement.FirstNode 则会把每个文本值
    // 物化为 XText，导致首次写入和解码后立即回写时分配大量临时节点。
    private static void WriteTree(ref WriteContext context, XContainer source)
    {
        var writer = new LinqWriter(context);
        try
        {
            source.WriteTo(writer);
        }
        finally
        {
            // 包括异常路径在内，将缓冲区所有权交回统一的清理逻辑。
            context = writer.Context;
        }
    }

    private sealed class LinqWriter(WriteContext context) : XmlWriter
    {
        public WriteContext Context = context;
        private string? _element;
        private string? _attribute;

        private static string Name(string? prefix, string localName)
            => string.IsNullOrEmpty(prefix) ? localName : prefix + ":" + localName;

        public override void WriteStartElement(string? prefix, string localName, string? ns)
        {
            FlushStart();
            _element = Name(prefix, localName);
        }

        public override void WriteStartAttribute(string? prefix, string localName, string? ns)
            => _attribute = Name(prefix, localName);

        public override void WriteEndAttribute() => _attribute = null;

        public override void WriteString(string? text)
        {
            if (_attribute != null)
                Context.AddAttribute(_attribute, text ?? string.Empty);
            else if (Context.Type != null)
                Context.PendingValue = text.AsMemory();
        }

        // 首个子元素或结束事件到来时，当前元素的类型、属性和文本才全部确定。
        // 只在此处提交一次，后续兄弟节点或父元素结束时无需再刷新。
        private void FlushStart()
        {
            if (_element == null) return;
            Context.StartElement(_element);
            Context.FlushPendingData();
            _element = null;
        }

        public override void WriteEndElement()
        {
            FlushStart();
            Context.WriteEndMarker();
        }

        public override void WriteFullEndElement() => WriteEndElement();

        // 与 XmlReader 路径一样，只处理元素、属性和普通文本。
        public override void WriteStartDocument() { }
        public override void WriteStartDocument(bool standalone) { }
        public override void WriteEndDocument() { }
        public override void WriteDocType(string name, string? pubid, string? sysid, string? subset) { }
        public override void WriteWhitespace(string? ws) { }
        public override void WriteCData(string? text) { }
        public override void WriteComment(string? text) { }
        public override void WriteProcessingInstruction(string name, string? text) { }
        public override void Flush() { }

        // 仅供 XContainer.WriteTo 调用，不接受原始 XML 片段或二进制输入。
        public override WriteState WriteState => WriteState.Content;
        public override string? LookupPrefix(string ns) => null;
        public override void WriteCharEntity(char ch) => throw new NotSupportedException();
        public override void WriteChars(char[] buffer, int index, int count) => throw new NotSupportedException();
        public override void WriteBase64(byte[] buffer, int index, int count) => throw new NotSupportedException();
        public override void WriteSurrogateCharEntity(char lowChar, char highChar) => throw new NotSupportedException();
        public override void WriteRaw(string data) => throw new NotSupportedException();
        public override void WriteRaw(char[] buffer, int index, int count) => throw new NotSupportedException();
        public override void WriteEntityRef(string name) => throw new NotSupportedException();
    }

    private static void WriteTree(ref WriteContext context, XmlDocument document)
    {
        var root = document.DocumentElement;
        if (root == null) return;

        XmlNode node = root;
        while (true)
        {
            if (node is XmlElement element)
            {
                context.FlushPendingData();
                if (element.HasAttributes)
                {
                    var attributes = element.Attributes;
                    for (var i = 0; i < attributes.Count; i++)
                    {
                        var attr = attributes[i];
                        context.AddAttribute(attr.Name, attr.Value);
                    }
                }

                context.StartElement(element.Name);
                if (element.FirstChild is { } first)
                {
                    node = first;
                    continue;
                }

                context.EndElement();
            }
            else if (node.NodeType == XmlNodeType.Text)
            {
                context.PendingValue = node.Value.AsMemory();
            }

            while (true)
            {
                if (node == root) return;
                if (node.NextSibling is { } next)
                {
                    node = next;
                    break;
                }

                node = node.ParentNode!;
                context.EndElement();
            }
        }
    }
}
