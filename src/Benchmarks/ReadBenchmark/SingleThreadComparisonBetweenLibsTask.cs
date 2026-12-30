using System.IO;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Order;
using KbinXml.Net;

namespace ReadBenchmark;

[Config(typeof(VersionComparisonConfig))]
[Orderer(SummaryOrderPolicy.FastestToSlowest)]
[MemoryDiagnoser]
public class SingleThreadComparisonBetweenLibsTask
{
    private byte[] _kbin = null!;

    [GlobalSetup]
    public void Setup()
    {
        _kbin = KbinConverter.Write(File.ReadAllText(@"data/small.xml"), KnownEncodings.UTF8);
    }

    [Benchmark]
    public object? ReadLinq()
    {
        return KbinConverter.ReadXmlLinq(_kbin);
    }
}
