using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml;

namespace KbinXml.Net.Internal.Providers;

internal sealed class XmlWriterProvider : WriterProvider
{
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
        _xmlWriter.WriteString(value ?? "");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void WriteAttribute(string name, string value)
    {
        _xmlWriter.WriteAttributeString(name, value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void WriteStartElement(string value)
    {
        _xmlWriter.WriteStartElement(KbinConverter.GetRepairedName(value, _readOptions.RepairedPrefix));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override void WriteEndElement()
    {
        _xmlWriter.WriteEndElement();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override object GetResult()
    {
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