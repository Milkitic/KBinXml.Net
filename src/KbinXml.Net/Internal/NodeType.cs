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

    public void ParseValues(Span<byte> destination, ReadOnlySpan<char> text,
        ReadOnlySpan<char> arrayCount, bool strict)
    {
        if (text.IsEmpty && strict && !destination.IsEmpty)
            throw new KbinException($"Node requires {destination.Length} bytes but has no text value.");

        var converter = Converter;
        var offset = 0;
        foreach (var token in text.SpanSplit(' '))
        {
            try
            {
                if (offset == destination.Length)
                {
                    if (strict)
                        throw new KbinArrayCountMissMatchException(arrayCount.ToString(), text.ToString().Split(' ').Length);

                    break;
                }

                converter.Deserialize(destination.Slice(offset, Size), token);
                offset += Size;
            }
            catch (Exception e)
            {
                throw new KbinException(
                    $"Error while writing data '{token.ToString()}'. See InnerException for more information.", e);
            }
        }

        if (offset == destination.Length) return;
        if (strict)
            throw new KbinArrayCountMissMatchException(arrayCount.ToString(), offset / Size);

        // 非严格模式下，缺失的尾部元素补零
        destination.Slice(offset).Clear();
    }

#if NET8_0_OR_GREATER
    [SkipLocalsInit]
#endif
    public string FormatValues(ReadOnlySpan<byte> source, int byteCount)
    {
        var converter = Converter;
        var builder = new ValueStringBuilder(stackalloc char[Constants.MaxStackLength]);
        for (var i = 0; i < byteCount / Size; i++)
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