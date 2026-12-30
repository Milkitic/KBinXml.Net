#if NET8_0_OR_GREATER
using System;
using System.Buffers;
using System.Text.Unicode;
using KbinXml.Net.Internal;

namespace KbinXml.Net;

public static partial class KbinConverter
{
    // 只接受 KBin 常见的无命名空间 XML 子集。遇到其他语法时丢弃两个暂存区，
    // 从头交给 XmlReader；在整份文档匹配完成前绝不写入调用方的流。
    private static class SimpleXml
    {
        // 限制回退重读成本和 UTF-8 输入的转码缓冲区大小。
        private const int MaxLength = 16 * 1024 * 1024;
        public static bool IsCandidate(object source) =>
            source is string { Length: >= 4 and <= MaxLength }
                or byte[] { Length: >= 4 and <= MaxLength };

        private const string Declaration = "<?xml version=\"1.0\" encoding=\"utf-8\"?>";
        private static readonly SearchValues<char> Whitespace = SearchValues.Create(" \t\r\n");

        public static bool TryWrite(ref WriteContext context, object source)
        {
            if (source is string text)
                return TryWriteDocument(ref context, text.AsMemory());

            ReadOnlySpan<byte> input = (byte[])source;
            if (input.StartsWith("\uFEFF"u8)) input = input[3..];
            var chars = ArrayPool<char>.Shared.Rent(input.Length);
            try
            {
                return Utf8.ToUtf16(input, chars, out _, out var length, replaceInvalidSequences: false) == OperationStatus.Done
                    && TryWriteDocument(ref context, chars.AsMemory(0, length));
            }
            finally
            {
                ArrayPool<char>.Shared.Return(chars);
            }
        }

        // 只在当前文档中复用名称，命中时压缩名称缓存也能直接使用引用比较。
        private struct NameEntry
        {
            public string Name;
            public NodeType? Type;
            public Range TypeSuffix;
        }

        private readonly struct NameCache : IDisposable
        {
            private readonly NameEntry[] _slots;
            private readonly int _mask;

            public NameCache(int length)
            {
                var capacity = length < 512 ? 32 : 512;
                _slots = ArrayPool<NameEntry>.Shared.Rent(capacity);
                Array.Clear(_slots, 0, capacity);
                _mask = capacity - 1;
            }

            public ref NameEntry Get(ReadOnlySpan<char> name)
            {
                // 探测次数设上限，避免大量不同名称将查找退化为线性扫描。
                var hash = string.GetHashCode(name, StringComparison.Ordinal);
                for (var i = 0; i < 8; i++)
                {
                    ref var slot = ref _slots[unchecked(hash + i) & _mask];
                    if (slot.Name == null)
                    {
                        slot.Name = name.ToString();
                        return ref slot;
                    }
                    if (name.SequenceEqual(slot.Name)) return ref slot;
                }

                ref var replacement = ref _slots[hash & _mask];
                replacement = new NameEntry { Name = name.ToString() };
                return ref replacement;
            }

            public void Dispose() => ArrayPool<NameEntry>.Shared.Return(_slots, clearArray: true);
        }

        private static bool TryWriteDocument(ref WriteContext context, ReadOnlyMemory<char> chars)
        {
            var xml = chars.Span;
            var length = xml.Length;
            using var names = new NameCache(length);
            Span<Range> open = stackalloc Range[64];
            var depth = 0;
            var pos = xml.StartsWith(Declaration) ? Declaration.Length : 0;

            do
            {
                if (pos == length) return false;
                if (xml[pos] != '<' && !ReadText(ref context, chars, ref pos, depth)) return false;
                pos++;
                if (pos == length) return false;
                if (xml[pos] == '/')
                {
                    if (depth == 0) return false;
                    var name = xml[open[--depth]];
                    if (!xml[++pos..].StartsWith(name)) return false;
                    pos += name.Length;
                    if (pos == length || xml[pos++] != '>') return false;
                    context.EndElement();
                    continue;
                }

                if (xml[pos] == '!' && depth != 0 && xml[pos..].StartsWith("!--"))
                {
                    pos += 3;
                    // XML 注释内部不允许出现双连字符，首个 "--" 必须紧接结束符。
                    var size = xml[pos..].IndexOf("--");
                    if (size < 0 || !IsPlainText(xml.Slice(pos, size))) return false;
                    pos += size + 2;
                    if (pos == length || xml[pos++] != '>') return false;
                    continue;
                }

                if (depth == open.Length) return false;
                var nameStart = pos;
                if (!ReadName(xml, ref pos)) return false;
                open[depth++] = nameStart..pos;
                ref var entry = ref names.Get(xml[nameStart..pos]);
                var element = entry.Name;
                context.FlushPendingData();
                if (xml[pos] is not ('>' or '/') &&
                    !TryReadSingleType(ref context, xml, ref entry, ref pos) &&
                    !ReadAttributeList(ref context, xml, chars, names, ref pos)) return false;
                context.StartElement(element);
                if (xml[pos..].StartsWith("/>"))
                {
                    context.EndElement();
                    depth--;
                    pos += 2;
                }
                else if (pos == length || xml[pos++] != '>') return false;
            } while (depth != 0);

            return !xml[pos..].ContainsAnyExcept(Whitespace);
        }

        private static bool ReadText(ref WriteContext context, ReadOnlyMemory<char> chars, ref int pos, int depth)
        {
            var xml = chars.Span;
            var start = pos;
            if (SkipWhitespace(xml, ref pos) && pos < xml.Length && xml[pos] == '<') return true;
            var end = xml[pos..].IndexOf('<');
            if (end < 0 || depth == 0) return false;
            pos += end;
            var value = xml[start..pos];
            if (value.Length >= Constants.MaxValueChars || !IsPlainText(value)) return false;
            if (value.ContainsAny('&', ']'))
            {
                if (value.Contains("]]>", StringComparison.Ordinal)) return false;
                if (value.Contains('&'))
                    return TryUnescape(ref context, value);
            }

            if (context.Type != null) context.PendingValue = chars[start..pos];
            return true;
        }

        private static bool ReadName(ReadOnlySpan<char> xml, ref int pos)
        {
            if (pos == xml.Length || !(char.IsAsciiLetter(xml[pos]) || xml[pos] == '_')) return false;
            var size = xml[pos..].IndexOfAnyExcept(Constants.XmlNameChars);
            if (size is < 1 or > 255) return false;
            pos += size;
            return true;
        }

        private static bool TryReadSingleType(ref WriteContext context, ReadOnlySpan<char> xml,
            ref NameEntry entry, ref int pos)
        {
            // 同名元素可有不同类型，只有属性原文和结束符都与上次相同才复用。
            if (entry.Type != null && xml[pos..].StartsWith(xml[entry.TypeSuffix]))
            {
                context.Type = entry.Type;
                pos += xml[entry.TypeSuffix].Length - 1;
                return true;
            }

            // 模板通常用连续空格对齐 __type，也常在结束符之前保留空格。
            var cursor = pos;
            const string prefix = "__type=";
            if (!SkipWhitespace(xml, ref cursor) || !xml[cursor..].StartsWith(prefix)) return false;
            cursor += prefix.Length;
            if (cursor == xml.Length || xml[cursor] is not ('"' or '\'')) return false;
            var quote = xml[cursor++];
            var size = xml[cursor..].IndexOf(quote);
            if (size is < 1 or > 32) return false;
            var name = xml.Slice(cursor, size);
            cursor += size + 1;
            SkipWhitespace(xml, ref cursor);
            if (cursor == xml.Length || xml[cursor] != '>' || NodeTypeFactory.Find(name) is not { } type)
                return false;

            entry.Type = type;
            entry.TypeSuffix = pos..(cursor + 1);
            context.Type = type;
            pos = cursor;
            return true;
        }

        private static bool SkipWhitespace(ReadOnlySpan<char> xml, ref int pos)
        {
            var start = pos;
            while (pos < xml.Length && xml[pos] is ' ' or '\t' or '\r' or '\n') pos++;
            return start != pos;
        }

        private static bool ReadAttributeList(ref WriteContext context, ReadOnlySpan<char> xml, ReadOnlyMemory<char> chars,
            NameCache names, ref int pos)
        {
            // 普通属性在输出时统一排序。按原始名称检查重复，避免前缀修复影响 XML 合法性判断。
            Span<Range> seen = stackalloc Range[16];
            var count = 0;
            var hasType = false;
            var hasLength = false;
            while (SkipWhitespace(xml, ref pos))
            {
                if (pos == xml.Length) return false;
                if (xml[pos] is '>' or '/') break;
                var start = pos;
                if (!ReadName(xml, ref pos)) return false;
                var name = xml[start..pos];
                SkipWhitespace(xml, ref pos);
                if (pos == xml.Length || xml[pos++] != '=') return false;
                SkipWhitespace(xml, ref pos);
                if (pos == xml.Length || xml[pos] is not ('"' or '\'')) return false;
                var quote = xml[pos++];
                var size = xml[pos..].IndexOf(quote);
                if (size < 0) return false;
                var value = xml.Slice(pos, size);
                pos += size + 1;
                if (!IsPlainText(value) || value.ContainsAny('<', '&')) return false;

                if (name is Constants.TypeAttribute)
                {
                    if (hasType || size > 32) return false;
                    hasType = true;
                    context.SetType(value);
                }
                else if (name is Constants.CountAttribute or Constants.SizeAttribute)
                {
                    if (hasLength || size > 32) return false;
                    hasLength = true;
                    if (name is Constants.CountAttribute) context.ArrayCount = chars.Slice(pos - size - 1, size);
                }
                else
                {
                    if (name is "xmlns" || count == seen.Length) return false;
                    foreach (var range in seen[..count])
                        if (name.SequenceEqual(xml[range])) return false;
                    seen[count++] = start..(start + name.Length);
                    var key = GetActualName(names.Get(name).Name, context.WriteOptions.RepairedPrefix);
                    context.PendingAttributes.Add(new PendingAttribute(key, chars.Slice(pos - size - 1, size)));
                }
            }

            return true;
        }

        private static bool IsPlainText(ReadOnlySpan<char> value) =>
            !value.ContainsAnyExceptInRange(' ', '\ud7ff') ||
            !value.ContainsAnyInRange('\0', '\x1f') &&
            !value.ContainsAnyInRange('\ud800', '\udfff') &&
            !value.ContainsAny('\ufffe', '\uffff');

        // 不带 __type 的文本不会写入数据区，但同样需要校验所有实体引用。
        private static bool TryUnescape(ref WriteContext context, ReadOnlySpan<char> value)
        {
            var buffer = context.Type == null ? default : context.GetValueBuffer(value.Length);
            var written = 0;
            int i;
            while ((i = value.IndexOf('&')) >= 0)
            {
                if (!buffer.IsEmpty) value[..i].CopyTo(buffer.Span[written..]);
                written += i;
                value = value[(i + 1)..];
                var end = value.IndexOf(';');
                if (end < 0) return false;
                var decoded = value[..end] switch
                {
                    "lt" => '<', "gt" => '>', "quot" => '"', "apos" => '\'', "amp" => '&', _ => '\0'
                };
                if (decoded == '\0') return false;
                if (!buffer.IsEmpty) buffer.Span[written] = decoded;
                written++;
                value = value[(end + 1)..];
            }

            if (!buffer.IsEmpty)
            {
                value.CopyTo(buffer.Span[written..]);
                context.PendingValue = buffer[..(written + value.Length)];
            }

            return true;
        }
    }
}
#endif
