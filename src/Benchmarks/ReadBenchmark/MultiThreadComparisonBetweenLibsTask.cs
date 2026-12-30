using System.IO;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Order;
using KbinXml.Net;

namespace ReadBenchmark;

[Config(typeof(VersionComparisonConfig))]
[Orderer(SummaryOrderPolicy.FastestToSlowest)]
[MemoryDiagnoser]
public class MultiThreadComparisonBetweenLibsTask
{
    private byte[] _kbin = null!;

    [GlobalSetup]
    public void Setup()
    {
        _kbin = KbinConverter.Write(File.ReadAllText(@"data/small.xml"), KnownEncodings.UTF8);
    }

    [Benchmark]
    public object? ReadLinq_32ThreadsX160()
    {
        return MultiThreadUtils.DoMultiThreadWork(_ =>
        {
            return KbinConverter.ReadXmlLinq(_kbin);
        }, 32, 5);
    }
}
