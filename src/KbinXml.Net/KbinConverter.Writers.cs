using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using KbinXml.Net.Internal;
using KbinXml.Net.Internal.Writers;
using KbinXml.Net.Utils;

namespace KbinXml.Net;

public static partial class KbinConverter
{
    #region byte[] returning methods

    /// <summary>
    /// Converts an XML document to KBin-formatted binary data.
    /// </summary>
    /// <param name="xml">The XML document to convert.</param>
    /// <param name="knownEncodings">The text encoding specification for the output KBin data.</param>
    /// <param name="writeOptions">Configuration options for the conversion process.</param>
    /// <returns>A byte array containing the KBin-formatted data.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="knownEncodings"/> specifies an unsupported encoding.</exception>
    /// <exception cref="KbinException">Invalid XML structure or data conversion error occurs.</exception>
    /// <remarks>
    /// <para>This method supports both compressed and uncompressed KBin formats.</para>
    /// <para>If <paramref name="writeOptions"/> is null, default options will be used.</para>
    /// </remarks>
    public static byte[] Write(XmlDocument xml, KnownEncodings knownEncodings, WriteOptions? writeOptions = null)
    {
        if (xml is null)
            throw new ArgumentNullException(nameof(xml));

        return WriteCore(xml, null, knownEncodings, writeOptions, out _)!;
    }

    /// <summary>
    /// Converts a LINQ-to-XML element/document to KBin-formatted binary data.
    /// </summary>
    /// <param name="xml">The XML element or document to convert. Must be a valid <see cref="XContainer"/> (XElement or XDocument).</param>
    /// <param name="knownEncodings">The text encoding specification for the output KBin data. See supported values in <see cref="KnownEncodings"/>.</param>
    /// <param name="writeOptions">Configuration options for serialization. When null, uses default compression and validation settings.</param>
    /// <returns>A byte array containing structured KBin data with proper section alignment.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> contains a null reference.</exception>
    /// <inheritdoc cref="Write(XmlDocument, KnownEncodings, WriteOptions?)"/>
    public static byte[] Write(XContainer xml, KnownEncodings knownEncodings, WriteOptions? writeOptions = null)
    {
        if (xml is null)
            throw new ArgumentNullException(nameof(xml));

        return WriteCore(xml, null, knownEncodings, writeOptions, out _)!;
    }

    /// <summary>
    /// Converts XML text to KBin-formatted binary data.
    /// </summary>
    /// <param name="xmlText">The XML string to convert. Must be well-formed XML 1.0 text.</param>
    /// <param name="knownEncodings">The character encoding scheme for text conversion. Affects string storage in KBin format.</param>
    /// <param name="writeOptions">Serialization control parameters. Null values enable default compression and error handling behavior.</param>
    /// <returns>A byte array containing the KBin binary output with proper header validation.</returns>
    /// <exception cref="ArgumentException"><paramref name="xmlText"/> contains invalid XML syntax.</exception>
    /// <inheritdoc cref="Write(XmlDocument, KnownEncodings, WriteOptions?)"/>
    public static byte[] Write(string xmlText, KnownEncodings knownEncodings, WriteOptions? writeOptions = null)
    {
        if (xmlText is null)
            throw new ArgumentNullException(nameof(xmlText));

        return WriteCore(xmlText, null, knownEncodings, writeOptions, out _)!;
    }

    /// <summary>
    /// Converts UTF-8 encoded XML bytes to KBin-formatted binary data.
    /// </summary>
    /// <param name="xmlBytes">The XML data to convert. Must be valid UTF-8 encoded bytes (with or without BOM).</param>
    /// <param name="knownEncodings">The target text encoding specification. Determines how strings are stored in the KBin output.</param>
    /// <param name="writeOptions">Serialization configuration parameters. Controls compression and validation behavior.</param>
    /// <returns>A byte array containing the complete KBin structure with node and data sections.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="xmlBytes"/> is a null reference.</exception>
    /// <inheritdoc cref="Write(XmlDocument, KnownEncodings, WriteOptions?)"/>
    public static byte[] Write(byte[] xmlBytes, KnownEncodings knownEncodings, WriteOptions? writeOptions = null)
    {
        if (xmlBytes is null)
            throw new ArgumentNullException(nameof(xmlBytes));

        return WriteCore(xmlBytes, null, knownEncodings, writeOptions, out _)!;
    }

    #endregion

    #region Stream-based writing methods

    /// <summary>
    /// Converts an XML document to KBin-formatted binary data and writes it to a stream.
    /// </summary>
    /// <param name="xml">The XML document to convert.</param>
    /// <param name="outputStream">The stream to write the KBin data to.</param>
    /// <param name="knownEncodings">The text encoding specification for the output KBin data.</param>
    /// <param name="writeOptions">Configuration options for the conversion process.</param>
    /// <returns>The total number of bytes written to the stream.</returns>
    public static int Write(XmlDocument xml, Stream outputStream, KnownEncodings knownEncodings,
        WriteOptions? writeOptions = null)
    {
        if (xml is null)
            throw new ArgumentNullException(nameof(xml));
        if (outputStream is null)
            throw new ArgumentNullException(nameof(outputStream));

        WriteCore(xml, outputStream, knownEncodings, writeOptions, out var written);
        return written;
    }

    /// <summary>
    /// Converts a LINQ-to-XML element/document to KBin-formatted binary data and writes it to a stream.
    /// </summary>
    /// <param name="xml">The XML element or document to convert.</param>
    /// <param name="outputStream">The stream to write the KBin data to.</param>
    /// <param name="knownEncodings">The text encoding specification for the output KBin data.</param>
    /// <param name="writeOptions">Configuration options for serialization.</param>
    /// <returns>The total number of bytes written to the stream.</returns>
    public static int Write(XContainer xml, Stream outputStream, KnownEncodings knownEncodings,
        WriteOptions? writeOptions = null)
    {
        if (xml is null)
            throw new ArgumentNullException(nameof(xml));
        if (outputStream is null)
            throw new ArgumentNullException(nameof(outputStream));

        WriteCore(xml, outputStream, knownEncodings, writeOptions, out var written);
        return written;
    }

    /// <summary>
    /// Converts XML text to KBin-formatted binary data and writes it to a stream.
    /// </summary>
    /// <param name="xmlText">The XML string to convert.</param>
    /// <param name="outputStream">The stream to write the KBin data to.</param>
    /// <param name="knownEncodings">The character encoding scheme for text conversion.</param>
    /// <param name="writeOptions">Serialization control parameters.</param>
    /// <returns>The total number of bytes written to the stream.</returns>
    public static int Write(string xmlText, Stream outputStream, KnownEncodings knownEncodings,
        WriteOptions? writeOptions = null)
    {
        if (xmlText is null)
            throw new ArgumentNullException(nameof(xmlText));
        if (outputStream is null)
            throw new ArgumentNullException(nameof(outputStream));

        WriteCore(xmlText, outputStream, knownEncodings, writeOptions, out var written);
        return written;
    }

    /// <summary>
    /// Converts UTF-8 encoded XML bytes to KBin-formatted binary data and writes it to a stream.
    /// </summary>
    /// <param name="xmlBytes">The XML data to convert.</param>
    /// <param name="outputStream">The stream to write the KBin data to.</param>
    /// <param name="knownEncodings">The target text encoding specification.</param>
    /// <param name="writeOptions">Serialization configuration parameters.</param>
    /// <returns>The total number of bytes written to the stream.</returns>
    public static int Write(byte[] xmlBytes, Stream outputStream, KnownEncodings knownEncodings,
        WriteOptions? writeOptions = null)
    {
        if (xmlBytes is null)
            throw new ArgumentNullException(nameof(xmlBytes));
        if (outputStream is null)
            throw new ArgumentNullException(nameof(outputStream));

        WriteCore(xmlBytes, outputStream, knownEncodings, writeOptions, out var written);
        return written;
    }

    /// <summary>
    /// Converts XML data from an input stream to KBin-formatted binary data and writes it to an output stream.
    /// </summary>
    /// <param name="inputStream">The stream containing the XML data to convert. Whitespace will be ignored.</param>
    /// <param name="outputStream">The stream to write the KBin data to.</param>
    /// <param name="knownEncodings">The target text encoding specification.</param>
    /// <param name="writeOptions">Serialization configuration parameters.</param>
    /// <returns>The total number of bytes written to the output stream.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="inputStream"/> or <paramref name="outputStream"/> is null.</exception>
    /// <inheritdoc cref="Write(XmlDocument, KnownEncodings, WriteOptions?)"/>
    public static int Write(Stream inputStream, Stream outputStream, KnownEncodings knownEncodings,
        WriteOptions? writeOptions = null)
    {
        if (inputStream is null)
            throw new ArgumentNullException(nameof(inputStream));
        if (outputStream is null)
            throw new ArgumentNullException(nameof(outputStream));

        WriteCore(inputStream, outputStream, knownEncodings, writeOptions, out var written);
        return written;
    }

    #endregion

    /// <summary>
    /// Central writing logic that handles context creation and disposal.
    /// </summary>
    private static byte[]? WriteCore(object source, Stream? outputStream, KnownEncodings knownEncodings,
        WriteOptions? writeOptions, out int written)
    {
        var encoding = knownEncodings.ToEncoding();
        writeOptions ??= new WriteOptions();
        if (!EncodingDictionary.ReverseEncodingMap.TryGetValue(encoding, out var encodingBytes))
            throw new ArgumentOutOfRangeException(nameof(encoding), encoding, "Unsupported encoding for KBin");

        var context = new WriteContext(encoding, writeOptions);
        try
        {
            if (source is XContainer linq)
                WriteTree(ref context, linq);
            else if (source is XmlDocument document)
                WriteTree(ref context, document);
            else
                WriteXml(ref context, source, encoding);

            context.FlushPendingData();
            context.NodeWriter.WriteU8((byte)ControlType.FileEnd | Constants.ArrayFlag);
            context.NodeWriter.Pad();
            context.DataWriter.FinalizeData();
            return FinalizeOutput(outputStream, ref context, encodingBytes, out written);
        }
        finally
        {
            context.Dispose();
        }
    }

    private static void WriteXml(ref WriteContext context, object source, Encoding encoding)
    {
#if NET8_0_OR_GREATER
        if (SimpleXml.IsCandidate(source))
        {
            if (SimpleXml.TryWrite(ref context, source)) return;

            // 回退前先清除试写的区段、对齐游标及待写属性。
            var previous = context;
            context = new WriteContext(encoding, previous.WriteOptions);
            previous.Dispose();
        }
#endif
        var settings = new XmlReaderSettings { IgnoreWhitespace = true };
        using var text = source is string xml ? new StringReader(xml) : null;
        using var bytes = source is byte[] data ? new MemoryStream(data) : null;
        using var reader = text != null ? XmlReader.Create(text, settings)
            : XmlReader.Create(bytes ?? (Stream)source, settings);
        var repairedPrefix = context.WriteOptions.RepairedPrefix;
        // 将保留属性名原子化到 NameTable，后续可用 ReferenceEquals 快速匹配
        var nameTable = reader.NameTable;
        context.NameType = nameTable.Add(Constants.TypeAttribute);
        context.NameCount = nameTable.Add(Constants.CountAttribute);
        context.NameSize = nameTable.Add(Constants.SizeAttribute);

        while (reader.Read())
        {
            ProcessSingleRead(ref context, reader, repairedPrefix);
        }
    }

    private static void ProcessSingleRead(ref WriteContext context, XmlReader reader, string? repairedPrefix)
    {
        switch (reader.NodeType)
        {
            case XmlNodeType.Element:
                ProcessElementRead(ref context, reader, repairedPrefix);
                break;
            case XmlNodeType.Text:
                context.ReadPendingValue(reader);
                break;
            case XmlNodeType.EndElement:
                context.EndElement();
                break;
        }
    }

    private static void ProcessElementRead(ref WriteContext context, XmlReader reader, string? repairedPrefix)
    {
        context.FlushPendingData();

        // 需先解析 __type / __count 属性以确定节点类型字节
        if (reader.AttributeCount > 0)
        {
            ProcessAttributes(reader, ref context, repairedPrefix);
        }

        context.StartElement(reader.Name);
        if (reader.IsEmptyElement)
            context.EndElement();
    }

    private static void ProcessAttributes(XmlReader reader, ref WriteContext context, string? repairedPrefix)
    {
        while (reader.MoveToNextAttribute())
        {
            if (reader.Prefix.Length > 0)
            {
                context.PendingAttributes.Add(
                    new PendingAttribute(GetActualName(reader.Name, repairedPrefix), reader.Value.AsMemory()));
                continue;
            }

            var localNameRef = reader.LocalName;
            if (ReferenceEquals(localNameRef, context.NameType))
            {
                context.ReadTypeValue(reader);
            }
            else if (ReferenceEquals(localNameRef, context.NameCount))
            {
                context.ReadArrayCount(reader);
            }
            else if (ReferenceEquals(localNameRef, context.NameSize))
            {
                // __size 忽略，写入时按实际二进制长度计算
            }
            else
            {
                context.PendingAttributes.Add(
                    new PendingAttribute(GetActualName(reader.Name, repairedPrefix), reader.Value.AsMemory()));
            }
        }

        reader.MoveToElement();
    }

    private static byte[]? FinalizeOutput(Stream? outputStream, ref WriteContext context, byte encoding,
        out int written)
    {
        var nodes = context.NodeWriter.Stream;
        var data = context.DataWriter.Stream;
        var nodeLength = checked((int)nodes.Length);
        var dataLength = checked((int)data.Length);
        written = checked(12 + nodeLength + dataLength);

        Span<byte> header = stackalloc byte[8];
        header[0] = 0xA0;
        header[1] = (byte)(context.NodeWriter.Compressed ? 0x42 : 0x45);
        header[2] = encoding;
        header[3] = (byte)~encoding;
        BitConverterHelper.WriteBeBytes(header.Slice(4), nodeLength);

        if (outputStream == null)
        {
            // 两个区段的长度已知，直接拷入最终数组，避免中间流和 ToArray 的二次拷贝。
            var result = new byte[written];
            header.CopyTo(result);
            nodes.WriteTo(result, 0, nodeLength, 8);
            BitConverterHelper.WriteBeBytes(result.AsSpan(8 + nodeLength), dataLength);
            data.WriteTo(result, 0, dataLength, 12 + nodeLength);
            return result;
        }

        outputStream.WriteSpan(header);
        nodes.WriteTo(outputStream);
        BitConverterHelper.WriteBeBytes(header, dataLength);
        outputStream.WriteSpan(header.Slice(0, 4));
        data.WriteTo(outputStream);
        return null;
    }

    private readonly struct PendingAttribute(string name, ReadOnlyMemory<char> value)
    {
        public readonly string Name = name;
        public readonly ReadOnlyMemory<char> Value = value;
    }

    private struct WriteContext : IDisposable
    {
        // 只有流式 XmlReader 路径需要分块读取，按首次使用租用缓冲区。
        private char[]? _typeBuffer;
        private char[]? _countBuffer;
        private char[]? _valueBuffer;

        public readonly WriteOptions WriteOptions;

#if NETSTANDARD2_0
        public readonly List<PendingAttribute> PendingAttributes = new(8); // 预分配一个合理容量
#else
        public RefValueList<PendingAttribute> PendingAttributes;
#endif
        public NodeWriter NodeWriter;
        public DataWriter DataWriter;

        public NodeType? Type;
        public ReadOnlyMemory<char> ArrayCount;
        public ReadOnlyMemory<char> PendingValue;

        public string? NameType;
        public string? NameCount;
        public string? NameSize;

        public WriteContext(Encoding encoding, WriteOptions writeOptions)
        {
            NodeWriter = new NodeWriter(writeOptions.Compress, encoding);
            DataWriter = new DataWriter(writeOptions.ZeroFillGap, encoding);
            WriteOptions = writeOptions;
        }

        public void ReadTypeValue(XmlReader reader)
        {
            _typeBuffer ??= ArrayPool<char>.Shared.Rent(32);
            ReadOnlySpan<char> name = reader.CanReadValueChunk
                ? _typeBuffer.AsSpan(0, reader.ReadValueChunk(_typeBuffer, 0, _typeBuffer.Length))
                : reader.Value.AsSpan();
            SetType(name);
        }

        public void SetType(ReadOnlySpan<char> name)
        {
            Type = name.IsEmpty ? null : NodeTypeFactory.Find(name)
                ?? throw new KbinTypeNotFoundException(name.ToString());
        }

        public void ReadArrayCount(XmlReader reader)
        {
            if (!reader.CanReadValueChunk)
            {
                ArrayCount = reader.Value.AsMemory();
                return;
            }

            _countBuffer ??= ArrayPool<char>.Shared.Rent(32);
            var length = reader.ReadValueChunk(_countBuffer, 0, _countBuffer.Length);
            ArrayCount = _countBuffer.AsMemory(0, length);
        }

#if NET8_0_OR_GREATER
        // 暂存值只在下一个文本事件前有效，实体解码不需要为每个节点构造字符串。
        public Memory<char> GetValueBuffer(int length)
        {
            if (_valueBuffer == null || _valueBuffer.Length < length)
            {
                var next = ArrayPool<char>.Shared.Rent(length);
                if (_valueBuffer != null) ArrayPool<char>.Shared.Return(_valueBuffer);
                _valueBuffer = next;
            }

            return _valueBuffer.AsMemory(0, length);
        }
#endif

        public void ReadPendingValue(XmlReader reader)
        {
            if (!reader.CanReadValueChunk)
            {
                PendingValue = reader.Value.AsMemory();
                return;
            }

            const int maxBufferSize = Constants.MaxValueChars;

            _valueBuffer ??= ArrayPool<char>.Shared.Rent(8192);
            var totalLength = reader.ReadValueChunk(_valueBuffer, 0, _valueBuffer.Length);

            // 未填满缓冲区说明单次已读完，走快速路径直接返回
            if (totalLength < _valueBuffer.Length)
            {
                PendingValue = _valueBuffer.AsMemory(0, totalLength);
                return;
            }

            while (totalLength == _valueBuffer.Length)
            {
                var newSize = Math.Min(_valueBuffer.Length * 2, maxBufferSize);
                if (newSize <= _valueBuffer.Length)
                {
                    throw new KbinException($"Value is too large to process. Exceeds {maxBufferSize} characters.");
                }

                var newBuffer = ArrayPool<char>.Shared.Rent(newSize);
                try
                {
                    _valueBuffer.AsSpan(0, totalLength).CopyTo(newBuffer);
                }
                catch
                {
                    ArrayPool<char>.Shared.Return(newBuffer);
                    throw;
                }

                ArrayPool<char>.Shared.Return(_valueBuffer);
                _valueBuffer = newBuffer;

                var remainingSpace = _valueBuffer.Length - totalLength;
                var charsRead = reader.ReadValueChunk(_valueBuffer, totalLength, remainingSpace);
                if (charsRead == 0) break; // EOF

                totalLength += charsRead;
            }

            PendingValue = _valueBuffer.AsMemory(0, totalLength);
        }

        public void StartElement(string name)
        {
            var code = Type?.Id ?? (byte)ControlType.NodeStart;
            if (Type != null && !ArrayCount.IsEmpty)
                code |= Constants.ArrayFlag;
            NodeWriter.WriteNode(code, GetActualName(name, WriteOptions.RepairedPrefix));
        }

        public void EndElement()
        {
            FlushPendingData();
            WriteEndMarker();
        }

        public void WriteEndMarker()
        {
            NodeWriter.WriteU8((byte)ControlType.NodeEnd | Constants.ArrayFlag);
        }

        public void AddAttribute(string name, string value)
        {
            switch (name)
            {
                case Constants.TypeAttribute:
                    SetType(value.AsSpan());
                    break;
                case Constants.CountAttribute:
                    ArrayCount = value.AsMemory();
                    break;
                case Constants.SizeAttribute:
                    break;
                default:
                    PendingAttributes.Add(new PendingAttribute(
                        GetActualName(name, WriteOptions.RepairedPrefix), value.AsMemory()));
                    break;
            }
        }

        public void FlushPendingData()
        {
            // 先写入当前节点值，再将暂存属性按名称排序输出
            if (Type is { } type)
            {
                if (type == NodeTypeFactory.String)
                    DataWriter.WriteString(PendingValue.Span);
                else if (type == NodeTypeFactory.Binary)
                    DataWriter.WriteBinary(PendingValue.Span);
                else
                    DataWriter.WritePrimitive(type, PendingValue.Span, ArrayCount.Span, WriteOptions.StrictMode);

                Type = null;
            }

            ArrayCount = default;
            PendingValue = default;
            if (PendingAttributes.Count > 0)
                ProcessAttributes();
        }

        private void ProcessAttributes()
        {
#if NETSTANDARD2_0
            var attributes = PendingAttributes;
            if (attributes.Count > 1)
#else
            var attributes = PendingAttributes.AsSpan();
            if (attributes.Length > 1)
#endif
                attributes.Sort(static (a, b) => string.CompareOrdinal(a.Name, b.Name));

            foreach (var attribute in attributes)
            {
                NodeWriter.WriteNode((byte)ControlType.Attribute, attribute.Name);
                DataWriter.WriteString(attribute.Value.Span);
            }

            PendingAttributes.Clear();
        }

        public void Dispose()
        {
            NodeWriter.Dispose();
            DataWriter.Dispose();
            if (_typeBuffer != null) ArrayPool<char>.Shared.Return(_typeBuffer);
            if (_valueBuffer != null) ArrayPool<char>.Shared.Return(_valueBuffer);
            if (_countBuffer != null) ArrayPool<char>.Shared.Return(_countBuffer);
#if !NETSTANDARD2_0
            PendingAttributes.Dispose();
#endif
        }
    }
}