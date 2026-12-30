using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml;

namespace KbinXml.Net.Internal.Providers;

internal sealed class XmlDocumentProvider : WriterProvider
{
    private readonly ReadOptions _readOptions;
    private readonly XmlDocument _xmlDocument;
    private readonly Stack<XmlNode> _nodeStack = new();

    public XmlDocumentProvider(Encoding encoding, ReadOptions readOptions) : base(encoding)
    {
        _readOptions = readOptions;
        _xmlDocument = new XmlDocument();
        _xmlDocument.InsertBefore(_xmlDocument.CreateXmlDeclaration("1.0", Encoding.WebName, null),
            _xmlDocument.DocumentElement);
        _nodeStack.Push(_xmlDocument);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void WriteStartDocument()
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void WriteElementValue(string? value)
    {
        var current = _nodeStack.Peek();
        current.InnerText = value!;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void WriteAttribute(string name, string value)
    {
        var attr = _xmlDocument.CreateAttribute(name);
        attr.Value = value;
        _nodeStack.Peek().Attributes!.Append(attr);
    }

    public override void WriteLeaf(string name, string type, string value)
    {
        var node = _xmlDocument.CreateElement(KbinConverter.GetRepairedName(name, _readOptions.RepairedPrefix));
        var attribute = _xmlDocument.CreateAttribute(string.Empty, Constants.TypeAttribute, string.Empty);
        attribute.AppendChild(_xmlDocument.CreateTextNode(type));
        node.Attributes.Append(attribute);
        node.AppendChild(_xmlDocument.CreateTextNode(value));
        _nodeStack.Peek().AppendChild(node);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void WriteStartElement(string elementName)
    {
        var node = _xmlDocument.CreateElement(KbinConverter.GetRepairedName(elementName, _readOptions.RepairedPrefix));
        _nodeStack.Push(node);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void WriteEndElement()
    {
        // 关闭时再挂到父节点，避免 AppendChild 对整条祖先链做循环引用检查。
        var node = _nodeStack.Pop();
        _nodeStack.Peek().AppendChild(node);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override object GetResult()
    {
        while (_nodeStack.Count > 1) WriteEndElement();
        return _xmlDocument;
    }
}