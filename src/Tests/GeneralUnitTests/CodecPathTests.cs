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
