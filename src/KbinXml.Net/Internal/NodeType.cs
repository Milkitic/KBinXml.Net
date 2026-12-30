using System;
using System.Runtime.CompilerServices;
using KbinXml.Net.Utils;

namespace KbinXml.Net.Internal;

internal sealed class NodeType
{
    public readonly byte Id;
    public readonly int ElementSize;
    public readonly int Size;
    public readonly int Count;
    public readonly string Name;
    private readonly ITypeConverter? _converter;

    public ITypeConverter Converter => _converter
        ?? throw new InvalidOperationException($"Node type '{Name}' has no fixed-size converter.");

    public NodeType(byte id, int size, int count, string name, ITypeConverter? converter)
    {
        Id = id;
        // 单个元素的总字节数（向量类型包含所有分量，供 __count 计算）
        ElementSize = size * count;
        Size = size;
        Count = count;
        Name = name;
        _converter = converter;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsScalar(bool isArray) => !isArray && Count == 1;

    public int ParseValues(ref ValueListBuilder<byte> builder,
        ReadOnlySpan<char> arrayCountSpan,
        ReadOnlySpan<char> pendingValueSpan,
        int requiredBytes, bool strictMode)
    {
        int bytesWritten = 0;
        var valueEnumerator = pendingValueSpan.SpanSplit(' ');
        foreach (var s in valueEnumerator)
        {
            try
            {
                if (bytesWritten == requiredBytes)
                {
                    if (strictMode)
                    {
                        throw new KbinArrayCountMissMatchException(arrayCountSpan.ToString(),
                            pendingValueSpan.ToString().Split(' ').Length);
                    }

                    break;
                }

                var add = Converter.Deserialize(ref builder, s);
                if (add < Size)
                {
                    builder.AppendZeros(Size - add);
                }

                bytesWritten += Size;
            }
            catch (Exception e)
            {
                throw new KbinException(
                    $"Error while writing data '{s.ToString()}'. See InnerException for more information.",
                    e);
            }
        }

        return bytesWritten;
    }

#if NET8_0_OR_GREATER
    [SkipLocalsInit]
#endif
    public string FormatValues(ReadOnlySpan<byte> source, int byteCount)
    {
        var converter = Converter;
        var builder = new ValueStringBuilder(stackalloc char[Constants.MaxStackLength]);
        var loopCount = byteCount / Size;
        for (var i = 0; i < loopCount; i++)
        {
            if (i != 0) builder.Append(' ');
            var value = source.Slice(i * Size, Size);
#if NET8_0_OR_GREATER
            converter.SerializeAppend(ref builder, value);
#else
            builder.Append(converter.Serialize(value));
#endif
        }

        return builder.ToString();
    }
}