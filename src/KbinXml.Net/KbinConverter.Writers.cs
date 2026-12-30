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
        using var ms = RecyclableMemoryStreamManager.GetStream("byte[] returning methods");
        Write(xml, ms, knownEncodings, writeOptions);
        return ms.ToArray();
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
        using var ms = RecyclableMemoryStreamManager.GetStream("byte[] returning methods");
        Write(xml, ms, knownEncodings, writeOptions);
        return ms.ToArray();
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
        using var ms = RecyclableMemoryStreamManager.GetStream("byte[] returning methods");
        Write(xmlText, ms, knownEncodings, writeOptions);
        return ms.ToArray();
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
        using var ms = RecyclableMemoryStreamManager.GetStream("byte[] returning methods");
        Write(xmlBytes, ms, knownEncodings, writeOptions);
        return ms.ToArray();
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

        using XmlReader reader = new XmlNodeReader(xml);
        return WriteCore(reader, outputStream, knownEncodings, writeOptions);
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

        using var reader = xml.CreateReader();
        return WriteCore(reader, outputStream, knownEncodings, writeOptions);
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

        using var textReader = new StringReader(xmlText);
        using var reader = XmlReader.Create(textReader, new XmlReaderSettings { IgnoreWhitespace = true });
        return WriteCore(reader, outputStream, knownEncodings, writeOptions);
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

        using var readerStream = new MemoryStream(xmlBytes);
        using var reader = XmlReader.Create(readerStream, new XmlReaderSettings { IgnoreWhitespace = true });
        return WriteCore(reader, outputStream, knownEncodings, writeOptions);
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

        using var reader = XmlReader.Create(inputStream, new XmlReaderSettings { IgnoreWhitespace = true });
        return WriteCore(reader, outputStream, knownEncodings, writeOptions);
    }

    #endregion

    /// <summary>
    /// Central writing logic that handles context creation and disposal.
    /// </summary>
    private static int WriteCore(XmlReader reader, Stream outputStream, KnownEncodings knownEncodings,
        WriteOptions? writeOptions)
    {
        var encoding = knownEncodings.ToEncoding();
        writeOptions ??= new WriteOptions();
        var context = new WriteContext(new NodeWriter(writeOptions.Compress, encoding),
            new DataWriter(writeOptions.ZeroFillGap, encoding), writeOptions);

        try
        {
            return WriterImpl(outputStream, encoding, ref context, reader, writeOptions);
        }
        finally
        {
            context.Dispose();
            context.DataWriter.Dispose();
            context.NodeWriter.Dispose();
        }
    }

    private static int WriterImpl(Stream outputStream, Encoding encoding, ref WriteContext context, XmlReader reader,
        WriteOptions writeOptions)
    {
        if (!EncodingDictionary.ReverseEncodingMap.TryGetValue(encoding, out var encodingBytes))
        {
            throw new ArgumentOutOfRangeException(nameof(encoding), encoding, "Unsupported encoding for KBin");
        }

        var repairedPrefix = writeOptions.RepairedPrefix;

        // 将保留属性名原子化到 NameTable，后续可用 ReferenceEquals 快速匹配
        var nameTable = reader.NameTable;
        context.NameType = nameTable.Add(Constants.TypeAttribute);
        context.NameCount = nameTable.Add(Constants.CountAttribute);
        context.NameSize = nameTable.Add(Constants.SizeAttribute);

        while (reader.Read())
        {
            ProcessSingleRead(ref context, reader, repairedPrefix);
        }

        context.FlushPendingData();

        context.NodeWriter.WriteU8((byte)ControlType.FileEnd | Constants.ArrayFlag);
        context.NodeWriter.Pad();
        context.DataWriter.FinalizeData();

        return FinalizeOutput(outputStream, ref context, encodingBytes);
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
                context.FlushPendingData();
                context.NodeWriter.WriteU8((byte)ControlType.NodeEnd | Constants.ArrayFlag);
                break;
            default:
                //Console.WriteLine("Other node {0} with value {1}",
                //    reader.NodeType, reader.Value);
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

        var code = (byte)ControlType.NodeStart;
        if (!context.TypeSpan.IsEmpty)
        {
            if (!NodeTypeFactory.TryGetNodeTypeId(context.TypeSpan, out var typeId))
            {
                throw new KbinTypeNotFoundException(context.TypeSpan.ToString());
            }

            context.TypeId = typeId;
            code = typeId;
            if (!context.ArrayCountSpan.IsEmpty)
                code |= Constants.ArrayFlag;
        }
        context.NodeWriter.WriteNode(code, GetActualName(reader.Name, repairedPrefix));

        if (reader.IsEmptyElement)
        {
            context.FlushPendingData();
            context.NodeWriter.WriteU8((byte)ControlType.NodeEnd | Constants.ArrayFlag);
        }
    }

    private static void ProcessAttributes(XmlReader reader, ref WriteContext context, string? repairedPrefix)
    {
        while (reader.MoveToNextAttribute())
        {
            if (reader.Prefix.Length > 0)
            {
                context.PendingAttributes.Add(
                    new KeyValuePair<string, string>(GetActualName(reader.Name, repairedPrefix), reader.Value));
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
                    new KeyValuePair<string, string>(GetActualName(reader.Name, repairedPrefix), reader.Value));
            }
        }

        reader.MoveToElement();
    }

    private static int FinalizeOutput(Stream outputStream, ref WriteContext context, byte encodingBytes)
    {
        var nodeLength = (int)context.NodeWriter.Stream.Length;
        var dataLength = (int)context.DataWriter.Stream.Length;

        var position = outputStream.Position;
        using var output = new BigEndianWriter(outputStream);

        //Write header data
        output.WriteU8(0xA0); // Signature
        output.WriteU8((byte)(context.NodeWriter.Compressed ? 0x42 : 0x45)); // Compression flag
        output.WriteU8(encodingBytes);
        output.WriteU8((byte)~encodingBytes);

        //Write node buffer length and contents.
        output.WriteS32(nodeLength);
        context.NodeWriter.Stream.WriteTo(outputStream);

        //Write data buffer length and contents.
        output.WriteS32(dataLength);
        context.DataWriter.Stream.WriteTo(outputStream);

        // Calculate total bytes written: Header (4) + NodeLen (4) + NodeData + DataLen (4) + Data
        return (int)(outputStream.Position - position);
    }

    private ref struct WriteContext : IDisposable
    {
        private readonly char[] _typeBuffer = ArrayPool<char>.Shared.Rent(32);
        private readonly char[] _countBuffer = ArrayPool<char>.Shared.Rent(32);
        private char[] _valueBuffer = ArrayPool<char>.Shared.Rent(8192);

        public readonly WriteOptions WriteOptions;

        // Todo: attributes ReadonlyMemory (micro)
#if NETSTANDARD2_0
        public readonly List<KeyValuePair<string, string>> PendingAttributes = new(8); // 预分配一个合理容量
#else
        public RefValueList<KeyValuePair<string, string>> PendingAttributes = new(8); // 预分配一个合理容量
#endif
        public NodeWriter NodeWriter;
        public DataWriter DataWriter;

        public ReadOnlySpan<char> TypeSpan = ReadOnlySpan<char>.Empty;
        public ReadOnlySpan<char> ArrayCountSpan = ReadOnlySpan<char>.Empty;
        public ReadOnlySpan<char> PendingValueSpan = ReadOnlySpan<char>.Empty;

        public string? NameType;
        public string? NameCount;
        public string? NameSize;

        public byte TypeId = 0;

        public WriteContext(NodeWriter nodeWriter, DataWriter dataWriter, WriteOptions writeOptions)
        {
            NodeWriter = nodeWriter;
            DataWriter = dataWriter;
            WriteOptions = writeOptions;
        }

        public void ReadTypeValue(XmlReader reader)
        {
            if (!reader.CanReadValueChunk)
            {
                TypeSpan = reader.Value.AsSpan();
                return;
            }

            var length = reader.ReadValueChunk(_typeBuffer, 0, _typeBuffer.Length);
            TypeSpan = _typeBuffer.AsSpan(0, length);
        }

        public void ReadArrayCount(XmlReader reader)
        {
            if (!reader.CanReadValueChunk)
            {
                ArrayCountSpan = reader.Value.AsSpan();
                return;
            }

            var length = reader.ReadValueChunk(_countBuffer, 0, _countBuffer.Length);
            ArrayCountSpan = _countBuffer.AsSpan(0, length);
        }

        public void ReadPendingValue(XmlReader reader)
        {
            if (!reader.CanReadValueChunk)
            {
                PendingValueSpan = reader.Value.AsSpan();
                return;
            }

            // 设定16MB为上限（8M chars = 16MB）
            const int maxBufferSize = 8 * 1024 * 1024;

            var totalLength = reader.ReadValueChunk(_valueBuffer, 0, _valueBuffer.Length);

            // 99%的情况一次就读完，直接返回
            if (totalLength < _valueBuffer.Length)
            {
                PendingValueSpan = _valueBuffer.AsSpan(0, totalLength);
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

            PendingValueSpan = _valueBuffer.AsSpan(0, totalLength);
        }

        public void FlushPendingData()
        {
            if (!TypeSpan.IsEmpty)
            {
                ProcessTypeData();
            }

            if (PendingAttributes.Count > 0)
            {
                ProcessAttributes();
            }
        }

        private void ProcessTypeData()
        {
            // 使用switch提高性能
            switch (TypeSpan)
            {
                case "str":
                    DataWriter.WriteString(PendingValueSpan);
                    break;
                case "bin":
                    DataWriter.WriteBinary(PendingValueSpan);
                    break;
                default:
                    ProcessComplexTypeData();
                    break;
            }

            // 重置状态
            ArrayCountSpan = ReadOnlySpan<char>.Empty;
            PendingValueSpan = ReadOnlySpan<char>.Empty;
            TypeSpan = ReadOnlySpan<char>.Empty;
            TypeId = 0;
        }

#if !NETSTANDARD2_0
        [System.Runtime.CompilerServices.SkipLocalsInit]
#endif
        private void ProcessComplexTypeData()
        {
            var type = NodeTypeFactory.GetNodeType(TypeId);
            var typeSize = type.Size;

            // Fast path for single number without array
            if (type.Count == 1 && ArrayCountSpan.IsEmpty)
            {
                FastProcessComplexTypeData(typeSize, type);
                return;
            }

            var requiredBytes = (uint)(typeSize * type.Count);
            if (!ArrayCountSpan.IsEmpty)
            {
                if (!ParseHelper.TryParseUInt32(ArrayCountSpan, out var count))
                {
                    throw new KbinException($"Invalid array count: {ArrayCountSpan.ToString()}");
                }

                requiredBytes *= count;
                DataWriter.WriteU32(requiredBytes);
            }

            if (requiredBytes > int.MaxValue)
            {
                throw new KbinException("Required bytes exceed maximum array size");
            }

            var iRequiredBytes = (int)requiredBytes;
            // 避免小数组的堆分配
            byte[]? arr = null;
            var span = iRequiredBytes <= Constants.MaxStackLength
                ? stackalloc byte[iRequiredBytes]
                : (arr = ArrayPool<byte>.Shared.Rent(iRequiredBytes)).AsSpan(0, iRequiredBytes);

            var builder = new ValueListBuilder<byte>(span);

            try
            {
                var strictMode = WriteOptions.StrictMode;
                if (PendingValueSpan.IsEmpty && strictMode && iRequiredBytes > 0)
                    throw new KbinException($"Node requires {iRequiredBytes} bytes but has no text value.");

                var bytesWritten = type.Deserialize(ref builder, ArrayCountSpan, PendingValueSpan,
                    iRequiredBytes, strictMode);
                // 处理可能的字节数不足情况
                if (bytesWritten != iRequiredBytes)
                {
                    if (strictMode)
                    {
                        throw new KbinArrayCountMissMatchException(ArrayCountSpan.ToString(),
                            builder.Length / typeSize);
                    }

                    // 填充剩余字节
                    builder.AppendZeros(iRequiredBytes - bytesWritten);
                }

                // 根据是否为数组选择合适的写入方法（count > 1的数据类型不为数组）
                // If array, force write 32bit
                var builderSpan = builder.AsSpan();
                if (!ArrayCountSpan.IsEmpty)
                {
                    DataWriter.Write32BitAligned(builderSpan);
                }
                else
                {
                    DataWriter.WriteBytes(builderSpan);
                }
            }
            finally
            {
                builder.Dispose();
                if (arr != null) ArrayPool<byte>.Shared.Return(arr);
            }
        }

        private void FastProcessComplexTypeData(int typeSize, NodeType type)
        {
            Span<byte> buffer = stackalloc byte[typeSize];
            try
            {
                type.Deserialize(buffer, PendingValueSpan);
            }
            catch (Exception e)
            {
                throw new KbinException(
                    $"Error while writing data '{PendingValueSpan.ToString()}'. See InnerException for more information.",
                    e);
            }

            DataWriter.WriteBytes(buffer);
        }

        private void ProcessAttributes()
        {
#if NETSTANDARD2_0
            // Xml Attribute排序
            if (PendingAttributes.Count > 1)
                PendingAttributes.Sort(static (a, b) => string.Compare(a.Key, b.Key, StringComparison.Ordinal));

            for (var i = 0; i < PendingAttributes.Count; i++)
            {
                var attribute = PendingAttributes[i];
                NodeWriter.WriteNode((byte)ControlType.Attribute, attribute.Key);
                DataWriter.WriteString(attribute.Value.AsSpan());
            }

            PendingAttributes.Clear();
#else
            var span = PendingAttributes.AsSpanUnsafe();
            // Xml Attribute排序
            if (span.Length > 1)
                span.Sort(static (a, b) => string.Compare(a.Key, b.Key, StringComparison.Ordinal));

            for (var i = 0; i < span.Length; i++)
            {
                var attribute = span[i];
                NodeWriter.WriteNode((byte)ControlType.Attribute, attribute.Key);
                DataWriter.WriteString(attribute.Value.AsSpan());
            }

            PendingAttributes.Clear();
#endif
        }

        public void Dispose()
        {
            ArrayPool<char>.Shared.Return(_typeBuffer);
            ArrayPool<char>.Shared.Return(_valueBuffer);
            ArrayPool<char>.Shared.Return(_countBuffer);
#if !NETSTANDARD2_0
            PendingAttributes.Dispose();
#endif
        }
    }
}