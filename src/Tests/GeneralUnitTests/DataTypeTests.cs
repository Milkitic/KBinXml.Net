using System;
using System.Text;
using System.Xml.Linq;
using KbinXml.Net;
using KbinXml.Net.Internal;
using KbinXml.Net.Internal.TypeConverters;
using KbinXml.Net.Utils;
using Xunit;
using Xunit.Abstractions;

namespace GeneralUnitTests
{
    /// <summary>
    /// Data Type Tests - Test conversion of various data types
    /// </summary>
    public class DataTypeTests
    {
        private readonly ITestOutputHelper _outputHelper;

        public DataTypeTests(ITestOutputHelper outputHelper)
        {
            _outputHelper = outputHelper;
#if NET8_0_OR_GREATER
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
#endif
        }

        [Fact]
        public void NodeTypeFactory_AllKnownTypes_MatchStableWireDefinitions()
        {
            for (byte id = 0; id < 64; id++)
            {
                var type = NodeTypeFactory.Find(id);
                if (!StableKbin.TypeDictionary.TypeMap.TryGetValue(id, out var expected))
                {
                    Assert.Null(type);
                    continue;
                }

                Assert.NotNull(type);
                Assert.Equal(id, type.Id);
                Assert.Equal(expected.Name, type.Name);
                Assert.Equal(expected.Size, type.Size);
                Assert.Equal(expected.Count, type.Count);
                Assert.Same(type, NodeTypeFactory.Find(expected.Name.AsSpan()));
            }
        }

        [Fact]
        public void Write_InterleavedValues_MatchesWireLayout()
        {
            const string xml = """
                <r>
                  <a __type="u8">1</a>
                  <b __type="u16">515</b>
                  <c __type="3u8">4 5 6</c>
                  <d __type="u8" __count="2">7 8</d>
                  <e __type="u8">9</e>
                  <f __type="2u8">10 11</f>
                  <g __type="u32">202182159</g>
                  <h __type="u8">16</h>
                </r>
                """;
            // 数据段布局：a/e/h 打包进首个 4 字节槽位（01 09 10 00），b/f 打包进第二个（02 03 0A 0B）
            const string expected = "A045A05F00000028" +
                                    "014072034061FE054062FE1B4063FE434064FE034065FE114066FE074067FE034068FEFEFF000000" +
                                    "000000180109100002030A0B0405060000000002070800000C0D0E0F";
            var bytes = KbinConverter.Write(xml, KnownEncodings.UTF8, new WriteOptions { Compress = false });
            Assert.Equal(expected, ConvertHelper.ToHexString(bytes));
            Assert.True(XNode.DeepEquals(XDocument.Parse(xml), KbinConverter.ReadXmlLinq(bytes)));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Write_VectorArraysAndStrings_PreservesAlignment(bool zeroFill)
        {
            const string xml = """
                <r>
                  <v __type="u8">17</v>
                  <v __type="3u8" __count="2">1 2 3 4 5 6</v>
                  <v __type="str">音</v>
                  <v __type="u16" __count="1">1025</v>
                  <v __type="bin" __size="3">010203</v>
                  <v __type="u8" __count="0"></v>
                  <v __type="u8">19</v>
                </r>
                """;
            var bytes = KbinConverter.Write(xml, KnownEncodings.UTF8, new WriteOptions { ZeroFillGap = zeroFill });
            Assert.Equal(XDocument.Parse(xml).ToString(), KbinConverter.ReadXmlLinq(bytes).ToString());
        }

        [Fact]
        public void Write_OverflowingArrayCount_ThrowsKbinException()
        {
            const string xml = """<v __type="u32" __count="1073741824" />""";
            Assert.Throws<KbinException>(() => KbinConverter.Write(xml, KnownEncodings.UTF8));
        }

        #region Numeric Type Tests

        [Theory]
        [InlineData("u8", "0", 0)]
        [InlineData("u8", "127", 127)]
        [InlineData("u8", "255", 255)]
        public void NumericTypeU8_ConversionIsCorrect(string type, string value, byte expected)
        {
            TestNumericTypeConversion(type, value);
        }

        [Theory]
        [InlineData("s8", "0", 0)]
        [InlineData("s8", "-128", -128)]
        [InlineData("s8", "127", 127)]
        public void NumericTypeS8_ConversionIsCorrect(string type, string value, sbyte expected)
        {
            TestNumericTypeConversion(type, value);
        }

        [Theory]
        [InlineData("u16", "0", 0U)]
        [InlineData("u16", "32767", 32767U)]
        [InlineData("u16", "65535", 65535U)]
        public void NumericTypeU16_ConversionIsCorrect(string type, string value, ushort expected)
        {
            TestNumericTypeConversion(type, value);
        }

        [Theory]
        [InlineData("s16", "0", 0)]
        [InlineData("s16", "-32768", -32768)]
        [InlineData("s16", "32767", 32767)]
        public void NumericTypeS16_ConversionIsCorrect(string type, string value, short expected)
        {
            TestNumericTypeConversion(type, value);
        }

        [Theory]
        [InlineData("u32", "0", 0U)]
        [InlineData("u32", "2147483647", 2147483647U)]
        [InlineData("u32", "4294967295", 4294967295U)]
        public void NumericTypeU32_ConversionIsCorrect(string type, string value, uint expected)
        {
            TestNumericTypeConversion(type, value);
        }

        [Theory]
        [InlineData("s32", "0", 0)]
        [InlineData("s32", "-2147483648", -2147483648)]
        [InlineData("s32", "2147483647", 2147483647)]
        public void NumericTypeS32_ConversionIsCorrect(string type, string value, int expected)
        {
            TestNumericTypeConversion(type, value);
        }

        [Theory]
        [InlineData("u64", "0", "0")]
        [InlineData("u64", "9223372036854775807", "9223372036854775807")]
        [InlineData("u64", "18446744073709551615", "18446744073709551615")]
        public void NumericTypeU64_ConversionIsCorrect(string type, string value, string expected)
        {
            TestNumericTypeConversion(type, value);
        }

        [Theory]
        [InlineData("s64", "0")]
        [InlineData("s64", "-9223372036854775808")]
        [InlineData("s64", "9223372036854775807")]
        public void NumericTypeS64_ConversionIsCorrect(string type, string value)
        {
            TestNumericTypeConversion(type, value);
        }

        private void TestNumericTypeConversion(string type, string value)
        {
            // Prepare XML
            var xml = $"<root><value __type=\"{type}\">{value}</value></root>";

            // Convert to Kbin and return
            var kbin = KbinConverter.Write(xml, KnownEncodings.UTF8);
            var result = KbinConverter.ReadXmlLinq(kbin);

            // Verify value is unchanged
            Assert.Equal(value, result.Root.Element("value").Value);

            // Verify type attribute is preserved
            Assert.Equal(type, result.Root.Element("value").Attribute("__type").Value);

            Assert.Equal(xml, result.ToString(SaveOptions.DisableFormatting));
        }

        #endregion

        #region String Type Tests

        [Theory]
        [InlineData("Hello World")]
        [InlineData("テスト文字列")]
        [InlineData("Special chars")]
        [InlineData("")]
        public void StringType_ConversionIsCorrect(string value)
        {
            // Prepare XML
            var xml = $"<root><value __type=\"str\">{value}</value></root>";

            // Convert to Kbin and return
            var kbin = KbinConverter.Write(xml, KnownEncodings.UTF8);
            var result = KbinConverter.ReadXmlLinq(kbin);

            // Verify value is unchanged
            Assert.Equal(value, result.Root.Element("value").Value);

            // Verify type attribute is preserved
            Assert.Equal("str", result.Root.Element("value").Attribute("__type").Value);

            Assert.Equal(xml, result.ToString(SaveOptions.DisableFormatting));
        }

        #endregion

        #region Binary Type Tests

        [Theory]
        [InlineData("deadbeef", 4)]
        [InlineData("0123456789abcdef", 8)]
        [InlineData("", 0)]
        public void BinaryType_ConversionIsCorrect(string hexValue, int size)
        {
            // Prepare XML
            var xml = $"<root><value __type=\"bin\" __size=\"{size}\">{hexValue}</value></root>";

            // Convert to Kbin and return
            var kbin = KbinConverter.Write(xml, KnownEncodings.UTF8);
            var result = KbinConverter.ReadXmlLinq(kbin);

            // Verify value is unchanged (ignoring case)
            Assert.Equal(hexValue.ToUpperInvariant(), result.Root.Element("value").Value.ToUpperInvariant());

            // Verify type attribute and size attribute are preserved
            Assert.Equal("bin", result.Root.Element("value").Attribute("__type").Value);
            Assert.Equal(size.ToString(), result.Root.Element("value").Attribute("__size").Value);

            Assert.Equal(xml, result.ToString(SaveOptions.DisableFormatting));
        }

        #endregion

        #region Array Type Tests

        [Theory]
        [InlineData("s8", "0 1 -1 127 -128", 5)]
        [InlineData("u16", "0 65535 1 2 3", 5)]
        [InlineData("s32", "-2147483648 0 2147483647", 3)]
        public void ArrayType_ConversionIsCorrect(string type, string values, int count)
        {
            // Prepare XML
            var xml = $"<root><array __type=\"{type}\" __count=\"{count}\">{values}</array></root>";

            // Convert to Kbin and return
            var kbin = KbinConverter.Write(xml, KnownEncodings.UTF8);
            var result = KbinConverter.ReadXmlLinq(kbin);

            // Verify value is unchanged
            Assert.Equal(values, result.Root.Element("array").Value);

            // Verify type attribute and count attribute are preserved
            Assert.Equal(type, result.Root.Element("array").Attribute("__type").Value);
            Assert.Equal(count.ToString(), result.Root.Element("array").Attribute("__count").Value);

            Assert.Equal(xml, result.ToString(SaveOptions.DisableFormatting));
        }

        #endregion

        #region IP4 Type Tests

        [Fact]
        public void Ip4Type_ConversionIsCorrect()
        {
            // Prepare XML
            var xml = "<root><ip __type=\"ip4\">192.168.1.1</ip></root>";

            // Convert to Kbin and return
            var kbin = KbinConverter.Write(xml, KnownEncodings.UTF8);
            var result = KbinConverter.ReadXmlLinq(kbin);

            // Verify value is unchanged
            Assert.Equal("192.168.1.1", result.Root.Element("ip").Value);

            // Verify type attribute is preserved
            Assert.Equal("ip4", result.Root.Element("ip").Attribute("__type").Value);

            Assert.Equal(xml, result.ToString(SaveOptions.DisableFormatting));
        }

        #endregion

        #region Type Converter Basic Tests

        [Fact]
        public void ByteConverterTest()
        {
            byte value = 123;
            string valueStr = value.ToString();

            // Test writing
            Span<byte> buffer = stackalloc byte[4];
            int bytesWritten = U8Converter.Instance.Deserialize(buffer, valueStr.AsSpan());

            Assert.Equal(1, bytesWritten);

            // Test reading
            var bytes = buffer.Slice(0, bytesWritten);
            string result = U8Converter.Instance.Serialize(bytes);

            Assert.Equal(valueStr, result);
        }

        [Fact]
        public void Int32ConverterTest()
        {
            int value = 123456789;
            string valueStr = value.ToString();

            // Test writing
            Span<byte> buffer = stackalloc byte[8];
            int bytesWritten = S32Converter.Instance.Deserialize(buffer, valueStr.AsSpan());

            Assert.Equal(4, bytesWritten);

            // Test reading
            var bytes = buffer.Slice(0, bytesWritten);
            string result = S32Converter.Instance.Serialize(bytes);

            Assert.Equal(valueStr, result);
        }

        [Fact]
        public void Ip4ConverterTest()
        {
            string value = "192.168.1.1";

            // Test writing
            Span<byte> buffer = stackalloc byte[4];
            int bytesWritten = Ip4Converter.Instance.Deserialize(buffer, value.AsSpan());

            Assert.Equal(4, bytesWritten);

            // Test reading
            var bytes = buffer.Slice(0, bytesWritten);
            string result = Ip4Converter.Instance.Serialize(bytes);

            Assert.Equal(value, result);
        }

        #endregion

        #region Exception Tests

        [Fact]
        public void InvalidValue_ThrowsException()
        {
            // Prepare invalid value XML (out of type range)
            var xml = "<root><value __type=\"u8\">256</value></root>";

            // Verify throws exception
            Assert.Throws<KbinException>(() => KbinConverter.Write(xml, KnownEncodings.UTF8));
        }

        [Fact]
        public void InvalidType_ThrowsException()
        {
            // Prepare invalid type XML
            var xml = "<root><value __type=\"invalid_type\">123</value></root>";

            // Verify throws exception
            Assert.Throws<KbinTypeNotFoundException>(() => KbinConverter.Write(xml, KnownEncodings.UTF8));
        }

        #endregion

        #region Primitive Type Conversion Tests

        [Theory]
        [ClassData(typeof(ByteTestData))]
        public void ByteTest(byte value)
        {
            CompareWithStableConverter(value, x => StableKbin.Converters.U8ToBytes(x.AsSpan()).ToArray(),
                x => StableKbin.Converters.U8ToString(x),
                U8Converter.Instance);
        }

        [Theory]
        [ClassData(typeof(SbyteTestData))]
        public void SbyteTest(sbyte value)
        {
            CompareWithStableConverter(value, x => StableKbin.Converters.S8ToBytes(x.AsSpan()).ToArray(),
                x => StableKbin.Converters.S8ToString(x),
                S8Converter.Instance);
        }

        [Theory]
        [ClassData(typeof(Int16TestData))]
        public void Int16Test(short value)
        {
            CompareWithStableConverter(value, x => StableKbin.Converters.S16ToBytes(x.AsSpan()).ToArray(),
                x => StableKbin.Converters.S16ToString(x),
                S16Converter.Instance);
        }

        [Theory]
        [ClassData(typeof(Int32TestData))]
        public void Int32Test(int value)
        {
            CompareWithStableConverter(value, x => StableKbin.Converters.S32ToBytes(x.AsSpan()).ToArray(),
                x => StableKbin.Converters.S32ToString(x),
                S32Converter.Instance);
        }

        [Theory]
        [ClassData(typeof(Int64TestData))]
        public void Int64Test(long value)
        {
            CompareWithStableConverter(value, x => StableKbin.Converters.S64ToBytes(x.AsSpan()).ToArray(),
                x => StableKbin.Converters.S64ToString(x),
                S64Converter.Instance);
        }

        [Theory]
        [ClassData(typeof(UInt16TestData))]
        public void UInt16Test(ushort value)
        {
            CompareWithStableConverter(value, x => StableKbin.Converters.U16ToBytes(x.AsSpan()).ToArray(),
                x => StableKbin.Converters.U16ToString(x),
                U16Converter.Instance);
        }

        [Theory]
        [ClassData(typeof(UInt32TestData))]
        public void UInt32Test(uint value)
        {
            CompareWithStableConverter(value, x => StableKbin.Converters.U32ToBytes(x.AsSpan()).ToArray(),
                x => StableKbin.Converters.U32ToString(x),
                U32Converter.Instance);
        }

        [Theory]
        [ClassData(typeof(UInt64TestData))]
        public void UInt64Test(ulong value)
        {
            CompareWithStableConverter(value, x => StableKbin.Converters.U64ToBytes(x.AsSpan()).ToArray(),
                x => StableKbin.Converters.U64ToString(x),
                U64Converter.Instance);
        }

        [Theory]
        [ClassData(typeof(SingleTestData))]
        public void SingleTest(float value)
        {
            CompareWithStableConverter(value, x => StableKbin.Converters.SingleToBytes(x.AsSpan()).ToArray(),
                x => StableKbin.Converters.SingleToString(x),
                FloatConverter.Instance);
        }

        [Theory]
        [ClassData(typeof(DoubleTestData))]
        public void DoubleTest(double value)
        {
            CompareWithStableConverter(value, x => StableKbin.Converters.DoubleToBytes(x.AsSpan()).ToArray(),
                x => StableKbin.Converters.DoubleToString(x),
                DoubleConverter.Instance);
        }

        [Theory]
        [ClassData(typeof(Ip4TestData))]
        public void Ip4Test(string value)
        {
            CompareWithStableConverter(value, x => StableKbin.Converters.Ip4ToBytes(x.AsSpan()).ToArray(),
                x => StableKbin.Converters.Ip4ToString(x),
                Ip4Converter.Instance);
        }

        private static void CompareWithStableConverter(object value,
            Func<string, byte[]> toBytesOld,
            Func<byte[], string> toStringOld,
            ITypeConverter converter)
        {
            var str = value.ToString();

            var bytes = toBytesOld(str);
            var bytes2 = new byte[bytes.Length];
            Assert.Equal(bytes.Length, converter.Deserialize(bytes2, str.AsSpan()));

            var output = toStringOld(bytes);
            var output2 = converter.Serialize(bytes2);

            Assert.Equal(bytes, bytes2);
            Assert.Equal(output, output2);
        }

        #endregion
    }
}
