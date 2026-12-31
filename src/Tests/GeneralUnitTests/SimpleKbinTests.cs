#if NET8_0_OR_GREATER
using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using KbinXml.Net;
using KbinXml.Simple;
using Xunit;

namespace GeneralUnitTests;

public class SimpleKbinTests
{
    [Fact]
    public void SmallValuesShareAnEarlierBlock()
    {
        var xml = XDocument.Parse("""
            <r>
              <a __type="u8">1</a>
              <b __type="u32">2</b>
              <c __type="u8">3</c>
            </r>
            """);
        var bytes = Convert.FromHexString(
            "A045A05F" + "00000014" +
            "014072" + "034061FE" + "074062FE" + "034063FE" + "FEFF000000" +
            "00000008" + "01030000" + "00000002");

        Assert.Equal(bytes, Kbin.Encode(xml, compressed: false));
        Assert.True(XNode.DeepEquals(xml, Kbin.Decode(bytes)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AllTypesMatchMainLibrary(bool compressed)
    {
        var xml = XDocument.Parse("""
            <root z="last" a="first">
              <items>
                <a __type="u8">0xFF</a>
                <b __type="u16">515</b>
                <c __type="3u8">4 5 6</c>
                <d __type="u8" __count="2">7 8</d>
                <e __type="u8">9</e>
                <f __type="2u8">10 11</f>
                <g __type="u16" __count="0"></g>
                <h __type="s64">-9223372036854775808</h>
                <i __type="u64">18446744073709551615</i>
                <j __type="str" tag="音">中文</j>
                <k __type="bin" __size="3">AB00CD</k>
                <empty />
              </items>
            </root>
            """);

        foreach (var type in StableKbin.TypeDictionary.TypeMap.Values)
        {
            if (type.Name is "bin" or "str")
                continue;
            string value = type.Name switch
            {
                "ip4" => "192.168.1.2",
                "float" or "double" => "-1.25",
                _ => "1"
            };
            string item = string.Join(" ", Enumerable.Repeat(value, type.Count));
            xml.Root.Add(new XElement("v", new XAttribute("__type", type.Name), item));
            xml.Root.Add(new XElement("v", new XAttribute("__type", type.Name),
                new XAttribute("__count", 2), item + " " + item));
        }

        var expected = KbinConverter.Write(xml, KnownEncodings.UTF8, new WriteOptions { Compress = compressed });
        Assert.Equal(expected, Kbin.Encode(xml, compressed: compressed));
        Assert.Equal(KbinConverter.ReadXmlLinq(expected).ToString(), Kbin.Decode(expected).ToString());
    }

    [Theory]
    [InlineData(0x20, KnownEncodings.ASCII, "Hello")]
    [InlineData(0x40, KnownEncodings.ISO_8859_1, "café")]
    [InlineData(0x60, KnownEncodings.EUC_JP, "日本語")]
    [InlineData(0x80, KnownEncodings.ShiftJIS, "音楽")]
    [InlineData(0xA0, KnownEncodings.UTF8, "你好")]
    public void StringsAndAttributesUseHeaderEncoding(byte id, KnownEncodings encoding, string text)
    {
        var xml = new XDocument(new XElement("Test_123", new XAttribute("__type", "str"),
            new XAttribute("attr", text), text));
        byte[] bytes = Kbin.Encode(xml, id);
        Assert.Equal(KbinConverter.Write(xml, encoding), bytes);
        Assert.True(XNode.DeepEquals(xml, Kbin.Decode(bytes)));
    }

    [Fact]
    public void UncompressedNameLengthCountsBytes()
    {
        var xml = XDocument.Parse("""<节点 中文="属性"><child-name /></节点>""");
        Assert.Throws<InvalidDataException>(() => Kbin.Encode(xml));
        byte[] bytes = Kbin.Encode(xml, compressed: false);
        Assert.True(XNode.DeepEquals(xml, Kbin.Decode(bytes)));
        Assert.True(XNode.DeepEquals(xml, KbinConverter.ReadXmlLinq(bytes)));
    }

    [Fact]
    public void InvalidLengthsAndHeadersAreRejected()
    {
        var invalid = XDocument.Parse("""<r __type="2s16" __count="2">1 2</r>""");
        Assert.Throws<InvalidDataException>(() => Kbin.Encode(invalid));
        byte[] bytes = Kbin.Encode(XDocument.Parse("<r/>"));
        Assert.Throws<InvalidDataException>(() => Kbin.Decode(bytes[..^1]));
        bytes[3] ^= 1;
        Assert.Throws<InvalidDataException>(() => Kbin.Decode(bytes));
    }
}
#endif
