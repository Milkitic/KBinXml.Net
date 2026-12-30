using System;
using System.Buffers;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml;

namespace KbinXml.Net.Internal.Providers;

internal sealed class XmlWriterProvider : WriterProvider
{
#if NET8_0_OR_GREATER
    private char[]? _leaves;
    private int _used;
    private int _depth;
#endif
    private readonly ReadOptions _readOptions;
    private readonly bool _returnStream;
    private bool _streamTransferred;
    private readonly MemoryStream _writerStream;
    private readonly XmlWriter _xmlWriter;

    public XmlWriterProvider(Encoding encoding, ReadOptions readOptions, bool returnStream = false) : base(encoding)
    {
        _readOptions = readOptions;
        _returnStream = returnStream;
        var settings = new XmlWriterSettings
        {
            Async = false,
            Encoding = encoding,
            Indent = false
        };
        _writerStream = KbinConverter.RecyclableMemoryStreamManager.GetStream("XmlWriterProvider");
        _xmlWriter = XmlWriter.Create(_writerStream, settings);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void WriteStartDocument()
    {
        _xmlWriter.WriteStartDocument();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void WriteElementValue(string? value)
    {
        FlushLeaves();
        _xmlWriter.WriteString(value ?? "");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void WriteAttribute(string name, string value)
    {
        FlushLeaves();
        _xmlWriter.WriteAttributeString(name, value);
    }

#if NET8_0_OR_GREATER
    // 仅合并无需转义的完整叶节点。文档根、复杂名称和特殊字符仍由 XmlWriter 校验和转义。
    public override void WriteLeaf(string name, string type, string value)
    {
        const int capacity = 4096;
        if (_depth == 0 || name.Length is 0 or > 255 ||
            !(char.IsAsciiLetter(name[0]) || name[0] == '_') ||
            name.AsSpan().ContainsAnyExcept(Constants.XmlNameChars) ||
            value.Length > capacity / 2 ||
            value.AsSpan().ContainsAnyExceptInRange(' ', '~') ||
            value.AsSpan().ContainsAny('<', '>', '&'))
        {
            base.WriteLeaf(name, type, value);
            return;
        }

        _leaves ??= ArrayPool<char>.Shared.Rent(capacity);
        const string attribute = " " + Constants.TypeAttribute + "=\"";
        const int delimiters = 6; // <  ">  </  >
        int length = delimiters + attribute.Length + name.Length * 2 + type.Length + value.Length;
        if (_leaves.Length - _used < length) FlushLeaves();

        var destination = _leaves.AsSpan(_used, length);
        destination[0] = '<';
        destination = destination[1..];
        Append(ref destination, name);
        Append(ref destination, attribute);
        Append(ref destination, type);
        Append(ref destination, "\">");
        Append(ref destination, value);
        Append(ref destination, "</");
        Append(ref destination, name);
        destination[0] = '>';
        _used += length;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Append(ref Span<char> destination, string text)
    {
        text.CopyTo(destination);
        destination = destination[text.Length..];
    }
#endif

    private void FlushLeaves()
    {
#if NET8_0_OR_GREATER
        if (_used == 0) return;
        _xmlWriter.WriteRaw(_leaves!, 0, _used);
        _used = 0;
#endif
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void WriteStartElement(string value)
    {
        FlushLeaves();
#if NET8_0_OR_GREATER
        _depth++;
#endif
        _xmlWriter.WriteStartElement(KbinConverter.GetRepairedName(value, _readOptions.RepairedPrefix));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void WriteEndElement()
    {
        FlushLeaves();
#if NET8_0_OR_GREATER
        _depth--;
#endif
        _xmlWriter.WriteEndElement();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override object GetResult()
    {
        FlushLeaves();
        _xmlWriter.Flush();
        if (_returnStream)
        {
            _writerStream.Seek(0, SeekOrigin.Begin);
            _streamTransferred = true;
            return _writerStream;
        }

        return _writerStream.ToArray();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void Dispose()
    {
#if NET8_0_OR_GREATER
        if (_leaves != null) ArrayPool<char>.Shared.Return(_leaves);
#endif
        try
        {
            _xmlWriter.Dispose();
        }
        finally
        {
            if (!_streamTransferred) _writerStream.Dispose();
        }
    }
}