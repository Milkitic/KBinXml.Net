#if NET8_0_OR_GREATER
using System;
using System.Buffers;
using System.Text.Unicode;
using System.Xml;
using KbinXml.Net.Internal;

namespace KbinXml.Net;

public static partial class KbinConverter
{
    // 只接受 KBin 常见的无命名空间 XML 子集。遇到其他语法时丢弃两个暂存区，
    // 从头交给 XmlReader；在整份文档匹配完成前绝不写入调用方的流。
    private static class SimpleXml
    {
        // 超大文档避免租用与输入等长的字符缓冲区。
        private const int MaxLength = 16 * 1024 * 1024;
        public static bool IsCandidate(object source) =>
            source is string { Length: >= 4 and <= MaxLength }
                or byte[] { Length: >= 4 and <= MaxLength };

        private const string Declaration = "<?xml version=\"1.0\" encoding=\"utf-8\"?>";
        private static readonly SearchValues<char> Whitespace = SearchValues.Create(" \t\r\n");

        public static bool TryWrite(ref WriteContext context, object source)
        {
            var length = source is string text ? text.Length : ((byte[])source).Length;
            var chars = ArrayPool<char>.Shared.Rent(length);
            try
            {
                if (source is byte[] bytes)
                {
                    ReadOnlySpan<byte> input = bytes;
                    if (input.StartsWith("\uFEFF"u8)) input = input[3..];
                    if (Utf8.ToUtf16(input, chars, out _, out length, replaceInvalidSequences: false) != OperationStatus.Done)
                        return false;
                }
                else
                {
                    ((string)source).CopyTo(chars);
                }

                return TryWriteDocument(ref context, chars, length);
            }
            finally
            {
                ArrayPool<char>.Shared.Return(chars);
            }
        }

        private static bool TryWriteDocument(ref WriteContext context, char[] chars, int length)
        {
            ReadOnlySpan<char> xml = chars.AsSpan(0, length);
            var names = new NameTable();
            Span<Range> open = stackalloc Range[64];
            var depth = 0;
            var pos = xml.StartsWith(Declaration) ? Declaration.Length : 0;

            do
            {
                var start = pos;
                var end = xml[pos..].IndexOf('<');
                if (end < 0) return false;
                pos += end + 1;
                var value = xml.Slice(start, end);
                if (value.ContainsAnyExcept(Whitespace))
                {
                    if (depth == 0 || value.Length >= Constants.MaxValueChars || !IsPlainText(value) ||
                        value.Contains("]]>", StringComparison.Ordinal))
                        return false;

                    if (value.Contains('&'))
                    {
                        var decoded = Unescape(value);
                        if (decoded == null) return false;
                        context.PendingValue = decoded.AsMemory();
                    }
                    else
                    {
                        context.PendingValue = chars.AsMemory(start, end);
                    }
                }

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
                var element = names.Add(chars, nameStart, pos - nameStart);
                context.FlushPendingData();
                if (!ReadAttributes(ref context, xml, chars, names, ref pos)) return false;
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

        private static bool ReadName(ReadOnlySpan<char> xml, ref int pos)
        {
            if (pos == xml.Length || !(char.IsAsciiLetter(xml[pos]) || xml[pos] == '_')) return false;
            var size = xml[pos..].IndexOfAnyExcept(Constants.XmlNameChars);
            if (size is < 1 or > 255) return false;
            pos += size;
            return true;
        }

        private static bool ReadAttributes(ref WriteContext context, ReadOnlySpan<char> xml, char[] chars,
            NameTable names, ref int pos)
        {
            if (xml[pos] is '>' or '/') return true;

            const string typePrefix = " __type=\"";
            if (xml[pos..].StartsWith(typePrefix))
            {
                var typeStart = pos + typePrefix.Length;
                var typeLength = xml[typeStart..].IndexOf('"');
                if (typeLength is > 0 and <= 32 && xml[(typeStart + typeLength + 1)..].StartsWith(">") &&
                    NodeTypeFactory.Find(xml.Slice(typeStart, typeLength)) is { } type)
                {
                    context.Type = type;
                    pos = typeStart + typeLength + 1;
                    return true;
                }
            }

            return ReadAttributeList(ref context, xml, chars, names, ref pos);
        }

        private static bool SkipWhitespace(ReadOnlySpan<char> xml, ref int pos)
        {
            var start = pos;
            while (pos < xml.Length && xml[pos] is ' ' or '\t' or '\r' or '\n') pos++;
            return start != pos;
        }

        private static bool ReadAttributeList(ref WriteContext context, ReadOnlySpan<char> xml, char[] chars,
            NameTable names, ref int pos)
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
                    if (name is Constants.CountAttribute) context.ArrayCount = chars.AsMemory(pos - size - 1, size);
                }
                else
                {
                    if (name is "xmlns" || count == seen.Length) return false;
                    foreach (var range in seen[..count])
                        if (name.SequenceEqual(xml[range])) return false;
                    seen[count++] = start..(start + name.Length);
                    var key = GetActualName(names.Add(chars, start, name.Length), context.WriteOptions.RepairedPrefix);
                    context.PendingAttributes.Add(new PendingAttribute(key, chars.AsMemory(pos - size - 1, size)));
                }
            }

            return true;
        }

        private static bool IsPlainText(ReadOnlySpan<char> value) =>
            !value.ContainsAnyInRange('\0', '\x1f') &&
            !value.ContainsAnyInRange('\ud800', '\udfff') &&
            !value.ContainsAny('\ufffe', '\uffff');

        private static string? Unescape(ReadOnlySpan<char> value)
        {
            var decoded = value.ToString().Replace("&lt;", "<").Replace("&gt;", ">")
                .Replace("&quot;", "\"").Replace("&apos;", "'");
            // &amp; 最后替换，避免把 &amp;lt; 解码两次。数字引用等交由 XmlReader。
            if (decoded.Replace("&amp;", "").Contains('&')) return null;
            return decoded.Replace("&amp;", "&");
        }
    }
}
#endif
