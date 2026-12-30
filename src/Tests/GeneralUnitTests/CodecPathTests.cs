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
    [InlineData("<x __type=\"str\">猫 &amp; &lt; &gt; &apos; &quot; &amp;lt;</x>")]
    [InlineData("<x __type=\"str\">&#x1f680; &amp; 🚀</x>")]
    [InlineData("<a z=\"1\" b=\"2\"/><x __type=\"str\">a\r\nb</x>")]
    [InlineData("<!-- comment --><x __type=\"str\"><![CDATA[x]]></x>")]
    [InlineData("<x __type=\"str\" a=\"&quot;\">a&#10;b</x>")]
    [InlineData("<x __type=\"s32\" __count=\"4\">-2147483648 0 +1 2147483647</x>")]
    [InlineData("<x __type=\"u32\" __count=\"3\">0xFF 00001 4294967295</x>")]
    [InlineData("<x __type=\"str\">  </x><x __type=\"str\"></x><y />")]
    [InlineData("<x __type=\"str\">before<child />after</x>")]
    [InlineData("<x xmlns:p=\"urn:test\" p:flag=\"a\" />")]
    [InlineData("<reply status='0' fault='1' dstid='node' expire='15'><m /></reply>")]
    [InlineData("<x   a='1'\r\n __count = '3' __type = \"s32\" b='2' >1 2 3</x>")]
    [InlineData("<a __type='str'>first<!-- note -->last</a><!-- end -->")]
    [InlineData("<a __type='str'>first<!-- note --></a><x y='1'/>")]
    [InlineData("<x __type='str' key='a\"b'>a &amp; b</x>")]
    [InlineData("<v __type=\"str\">abc</v><v __type=\"str\" key=\"x\">def</v><v>ignored</v>")]
    [InlineData("<v __type='s32'>-1</v><v __type='s32' __count='2'>2 3</v><v __type='u8'>4</v>")]
    [InlineData("<v __type='str'>&amp;</v><v __type='str'>&amp;lt; &apos; &quot;</v>")]
    public void MemoryInputs_MatchXmlReader_AndOnlyCommitOnce(string body)
    {
        var xml = Prefix + body + "</root>";
        var expected = WriteWithReader(xml);
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(xml)).ToArray();
        Assert.Equal(expected, KbinConverter.Write(xml, Utf8));
        Assert.Equal(expected, KbinConverter.Write(bytes, Utf8));

        using var output = new MemoryStream();
        output.WriteByte(42);
        Assert.Equal(expected.Length, KbinConverter.Write(bytes, output, Utf8));
        Assert.Equal(new byte[] { 42 }.Concat(expected), output.ToArray());
    }

    [Theory]
    [InlineData("<x></y></root>")]
    [InlineData("<x a=\"1\" a=\"2\"/></root>")]
    [InlineData("<x __type=\"str\" __type=\"str\" /></root>")]
    [InlineData("<x z='1' y='2' z='3'/></root>")]
    [InlineData("<x a='1'b='2'/></root>")]
    [InlineData("<x a='1' b='2></x></root>")]
    [InlineData("<x a='1' a = \"3\"/></root>")]
    [InlineData("<x __count='1' b='a' __count='2'/></root>")]
    [InlineData("<!--a--b--></root>")]
    [InlineData("<!--a---></root>")]
    [InlineData("<!--\u0001--></root>")]
    [InlineData("<x>]]></x></root>")]
    [InlineData("<x>&unknown;</x></root>")]
    [InlineData("<x>\u0001</x></root>")]
    [InlineData("</root><second/>")]
    [InlineData("</root>trailing")]
    [InlineData("<x")]
    public void InvalidXml_AfterValidNodes_DoesNotCommit(string suffix)
    {
        using var output = new MemoryStream();
        var xml = Prefix + suffix;
        Assert.Throws<XmlException>(() => KbinConverter.Write(xml, output, Utf8));
        Assert.Throws<XmlException>(() => KbinConverter.Write(Encoding.UTF8.GetBytes(xml), output, Utf8));
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void InvalidUtf8_DoesNotCommit()
    {
        var bytes = Encoding.UTF8.GetBytes(Prefix + "<x __type=\"str\">!</x></root>");
        bytes[Array.IndexOf(bytes, (byte)'!')] = 0xff;
        using var output = new MemoryStream();
        Assert.Throws<XmlException>(() => KbinConverter.Write(bytes, output, Utf8));
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void DeepAndNonUtf8Inputs_FallBackToReader()
    {
        var xml = string.Concat(Enumerable.Repeat("<a>", 100)) + "<x __type=\"str\">猫</x>" +
                  string.Concat(Enumerable.Repeat("</a>", 100));
        var expected = WriteWithReader(xml);
        var utf16 = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(xml)).ToArray();
        Assert.Equal(expected, KbinConverter.Write(xml, Utf8));
        Assert.Equal(expected, KbinConverter.Write(utf16, Utf8));
        Assert.Equal(expected, KbinConverter.Write(XElement.Parse(xml), Utf8));
    }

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

    [Theory]
    [InlineData(0)]
    [InlineData(4087)]
    [InlineData(4088)]
    [InlineData(4089)]
    [InlineData(8193)]
    [InlineData(131073)]
    public void GrowingSections_PreserveOffsetsAndAlignment(int length)
    {
        var text = new string('a', length);
        var xml = "<root><a __type='u8'>1</a><b __type='str'>" + text +
                  "</b><c __type='u8'>2</c><d __type='s16'>-3</d></root>";
        var expected = KbinConverter.Write(xml, Utf8);
        using var output = new MemoryStream();
        output.WriteByte(71);
        Assert.Equal(expected.Length, KbinConverter.Write(XElement.Parse(xml), output, Utf8));
        Assert.Equal(expected, output.ToArray().Skip(1));
        var root = KbinConverter.ReadXmlLinq(expected).Root;
        Assert.Equal("1", root.Element("a").Value);
        Assert.Equal(text, root.Element("b").Value);
        Assert.Equal("2", root.Element("c").Value);
        Assert.Equal("-3", root.Element("d").Value);
    }
}
