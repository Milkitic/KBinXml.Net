#if !KBIN_LEGACY_VERSION
using System.IO;
using System.Text;
using System.Xml.Linq;
using BenchmarkDotNet.Attributes;
using KbinXml.Net;

namespace WriteBenchmark;

// 模拟响应封装后的编码阶段，复用目标流，避免把模板渲染、建树和流扩容算入编码耗时。
[MemoryDiagnoser]
public class ResponseEncodingBenchmark
{
    private readonly WriteOptions _options = new() { StrictMode = false, RepairedPrefix = "__KBIN_PREFIX__" };
    private readonly MemoryStream _output = new();
    private string _xml = null!;
    private byte[] _bytes = null!;
    private XElement _element = null!;

    [Params("empty", "binaries", "small", "test_case", "test_case2")]
    public string Payload { get; set; } = null!;

    [GlobalSetup]
    public void Setup()
    {
        var body = Payload == "empty" ? "<module/>" : File.ReadAllText(Path.Combine("data", Payload + ".xml"));
        _xml = "<response status=\"0\" fault=\"0\" dstid=\"12345678ABCDCEFA12FA\" expire=\"999\">" +
               body + "</response>";
        _bytes = Encoding.UTF8.GetBytes(_xml);
        _element = XElement.Parse(_xml);
        using var input = new MemoryStream(_bytes);
        KbinConverter.Write(input, _output, KnownEncodings.UTF8, _options);
    }

    [Benchmark]
    public int WriteString()
    {
        _output.Position = 0;
        return KbinConverter.Write(_xml, _output, KnownEncodings.UTF8, _options);
    }

    [Benchmark]
    public int WriteBytes()
    {
        _output.Position = 0;
        return KbinConverter.Write(_bytes, _output, KnownEncodings.UTF8, _options);
    }

    [Benchmark]
    public int WriteElement()
    {
        _output.Position = 0;
        return KbinConverter.Write(_element, _output, KnownEncodings.UTF8, _options);
    }

    [GlobalCleanup]
    public void Cleanup() => _output.Dispose();
}
#endif
