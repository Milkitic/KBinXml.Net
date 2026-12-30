using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using KbinXml.Net;
using Xunit;

namespace GeneralUnitTests;

public class CodecPathTests
{
    private const KnownEncodings Utf8 = KnownEncodings.UTF8;

    // Stream 输入始终经 XmlReader 解析，可作为内存输入和 DOM 遍历的对照。
    private static byte[] WriteWithReader(string xml, WriteOptions options = null)
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        using var output = new MemoryStream();
        var written = KbinConverter.Write(input, output, Utf8, options);
        Assert.Equal(output.Length, written);
        return output.ToArray();
    }

    private static string Prefix => "<root>" +
        string.Concat(Enumerable.Repeat("<v __type=\"u8\">17</v>", 20));

    [Theory]
    [InlineData("s8", "128")]
    [InlineData("u8", "256")]
    [InlineData("s16", "32768")]
    [InlineData("u16", "65536")]
    [InlineData("s32", "2147483648")]
    [InlineData("u32", "4294967296")]
    public void OutOfRangeNumbers_KeepOverflowException(string type, string value)
    {
        var xml = Prefix + $"<n __type=\"{type}\">{value}</n></root>";
        var error = Assert.Throws<KbinException>(() => KbinConverter.Write(xml, Utf8));
        Assert.IsType<OverflowException>(error.InnerException);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Trees_MatchReader_AndStayWithinSubtree(bool compress)
    {
        var xml = "<root b=\"2\" a=\"1\"><t __type=\"str\">猫 &amp; fish</t><!--ignore-->" +
                  "<a __type=\"s16\" __count=\"3\">-32768 +1 32767</a><b />" +
                  "<e __type=\"str\"></e><f __type=\"str\"><![CDATA[ignored]]></f></root>";
        var options = new WriteOptions { Compress = compress };
        var expected = WriteWithReader(xml, options);
        var parent = XElement.Parse("<parent>" + xml + "<sibling/></parent>");
        var document = new XmlDocument();
        document.LoadXml(xml);
        Assert.Equal(expected, KbinConverter.Write(parent.Element("root"), Utf8, options));
        Assert.Equal(expected, KbinConverter.Write(document, Utf8, options));
    }

    [Theory]
    [InlineData("<x __type=\"str\" b=\"\" a=\"A\">first<!--comment-->second</x>")]
    [InlineData("<x __type=\"str\"><![CDATA[ignored]]>plain</x>")]
    [InlineData("<x __type=\"str\">before<y __type=\"u8\">42</y>after</x>")]
    [InlineData("<x plain=\"p\" __count=\"2\" __type=\"u16\">0 65535</x>")]
    [InlineData("<root xmlns:p=\"urn:example\"><p:x p:attr=\"ok\" /></root>")]
    [InlineData("<root xmlns=\"urn:example\"><child a=\"value\"/></root>")]
    public void LinqWriter_PreservesNodeAndAttributeOrder(string xml)
    {
        var document = XDocument.Parse(xml);
        var expected = WriteWithReader(xml);
        Assert.Equal(expected, KbinConverter.Write(document, Utf8));
        Assert.Equal(expected, KbinConverter.Write(document.Root, Utf8));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InterleavedSmallValues_BackfillAcrossStreamBlocks(bool zeroFill)
    {
        var large = new string('a', 300001);
        var source = $"<r><a __type=\"u8\">11</a><b __type=\"u16\">1234</b>" +
                     $"<s __type=\"str\">{large}</s><c __type=\"u8\">22</c>" +
                     "<d __type=\"u16\">4567</d><e __type=\"s32\">-3</e></r>";
        var bytes = KbinConverter.Write(source, Utf8, new WriteOptions { ZeroFillGap = zeroFill });
        var xml = KbinConverter.ReadXmlLinq(bytes);
        Assert.True(XNode.DeepEquals(XDocument.Parse(source), xml));
    }

    [Fact]
    public void BatchedLeaves_RespectEscapingAndStringCacheCollisions()
    {
        var root = new XElement("root");
        var values = new[] { "axz", "ayz", "", "a&b", "<x>", "テスト", "a\"b", "😀" };
        for (var i = 0; i < 2000; i++)
            root.Add(new XElement("item", new XAttribute("__type", "str"), values[i % values.Length]));

        var bytes = KbinConverter.Write(root, Utf8);
        var raw = KbinConverter.ReadXmlBytes(bytes);
        using var stream = KbinConverter.GetXmlStream(bytes);
        Assert.Equal(raw, stream.ToArray());
        Assert.True(XNode.DeepEquals(root, XElement.Load(stream)));
        Assert.True(XNode.DeepEquals(root, KbinConverter.ReadXmlLinq(bytes).Root));
        Assert.Equal(bytes, KbinConverter.Write(KbinConverter.ReadXml(bytes), Utf8));
    }
}
