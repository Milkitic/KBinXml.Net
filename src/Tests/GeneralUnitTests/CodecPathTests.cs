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
}
