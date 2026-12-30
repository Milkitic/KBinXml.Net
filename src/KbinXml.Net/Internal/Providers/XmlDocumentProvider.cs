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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void WriteStartElement(string elementName)
    {
        var current = _nodeStack.Peek();
        var node = _xmlDocument.CreateElement(KbinConverter.GetRepairedName(elementName, _readOptions.RepairedPrefix));
        current.AppendChild(node);
        _nodeStack.Push(node);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void WriteEndElement()
    {
        _nodeStack.Pop();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override object GetResult()
    {
        return _xmlDocument;
    }
}