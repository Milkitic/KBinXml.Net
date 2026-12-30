using System;
using System.Runtime.CompilerServices;
using KbinXml.Net.Utils;

namespace KbinXml.Net.Internal;

internal class NodeType
{
    public readonly byte Id;
    public readonly int ElementSize;
    public readonly int Size;
    public readonly int Count;
    public readonly string Name;

    public NodeType(byte id, int size, int count, string name)
    {
        Id = id;
        // 单个元素的总字节数（向量类型包含所有分量，供 __count 计算）
        ElementSize = size * count;
        Size = size;
        Count = count;
        Name = name;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsScalar(bool isArray) => !isArray && Count == 1;

    private InvalidOperationException NoConverter() => new($"Node type '{Name}' has no fixed-size converter.");

    public virtual void Deserialize(Span<byte> destination, ReadOnlySpan<char> text) => throw NoConverter();
    public virtual string Serialize(ReadOnlySpan<byte> source) => throw NoConverter();
    public virtual void ParseValues(Span<byte> destination, ReadOnlySpan<char> text,
        ReadOnlySpan<char> arrayCount, bool strict) => throw NoConverter();
    public virtual string FormatValues(ReadOnlySpan<byte> source, int byteCount) => throw NoConverter();
}

// 对每种无状态转换器生成专用循环，数组只在入口分派一次，元素转换可以内联。
internal sealed class FixedNodeType<T>(byte id, int size, int count, string name, T converter) : NodeType(id, size, count, name)
    where T : struct, ITypeConverter
{
    public override void Deserialize(Span<byte> destination, ReadOnlySpan<char> text)
        => converter.Deserialize(destination, text);

    public override string Serialize(ReadOnlySpan<byte> source) => converter.Serialize(source);

    public override void ParseValues(Span<byte> destination, ReadOnlySpan<char> text,
        ReadOnlySpan<char> arrayCount, bool strict)
    {
        if (text.IsEmpty && strict && !destination.IsEmpty)
            throw new KbinException($"Node requires {destination.Length} bytes but has no text value.");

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
    public override string FormatValues(ReadOnlySpan<byte> source, int byteCount)
    {
        var builder = new ValueStringBuilder(stackalloc char[Constants.MaxStackLength]);
        var elementCount = byteCount / Size;
        for (var i = 0; i < elementCount; i++)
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