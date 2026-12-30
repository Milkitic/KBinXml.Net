using System;
using System.Buffers;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml.Linq;

namespace KbinXml.Net.Internal.Providers;

internal sealed class XDocumentProvider : WriterProvider
{
    private static readonly XName TypeName = Constants.TypeAttribute;
    private const int CacheSize = 256;
    private (string? Name, XName? Resolved)[]? _names;
    private readonly ReadOptions _readOptions;
    private readonly XDocument _xDocument;
    private readonly Stack<XContainer> _nodeStack = new();

    public XDocumentProvider(Encoding encoding, ReadOptions readOptions) : base(encoding)
    {
        _readOptions = readOptions;
        _xDocument = new XDocument(new XDeclaration("1.0", encoding.WebName, null));
        _nodeStack.Push(_xDocument);
    }

    private XName ElementName(string name)
    {
        if (_names == null)
        {
            _names = ArrayPool<(string?, XName?)>.Shared.Rent(CacheSize);
            Array.Clear(_names, 0, CacheSize);
        }

        var slot = RuntimeHelpers.GetHashCode(name) & (CacheSize - 1);
        // 压缩名称缓存复用同一 string 引用。XName 可能来自其他文档，需单独保存原始键。
        ref var entry = ref _names[slot];
        if (ReferenceEquals(entry.Name, name)) return entry.Resolved!;
        var resolved = XName.Get(KbinConverter.GetRepairedName(name, _readOptions.RepairedPrefix));
        entry = (name, resolved);
        return resolved;
    }

    public override void Dispose()
    {
        if (_names != null) ArrayPool<(string?, XName?)>.Shared.Return(_names, clearArray: true);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void WriteStartDocument()
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void WriteElementValue(string? value)
    {
        var current = _nodeStack.Peek();
        current.Add(value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void WriteAttribute(string name, string value)
    {
        _nodeStack.Peek().Add(new XAttribute(XName.Get(name), value));
        KbinConverter.Logger.LogXmlAttribute(name, value);
    }

    public override void WriteLeaf(string name, string type, string value)
    {
        // 在挂到父节点之前完成属性和正文，避免反复向上查找变更监听器。
        var node = new XElement(ElementName(name), value);
        node.Add(new XAttribute(TypeName, type));
        _nodeStack.Peek().Add(node);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void WriteStartElement(string elementName)
    {
        _nodeStack.Push(new XElement(ElementName(elementName)));
        KbinConverter.Logger.LogXmlNodeStart(_nodeStack);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void WriteEndElement()
    {
        KbinConverter.Logger.LogXmlNodeEnd(_nodeStack);
        var node = _nodeStack.Pop();
        _nodeStack.Peek().Add(node);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override object GetResult()
    {
        while (_nodeStack.Count > 1) WriteEndElement();
        return _xDocument;
    }
}