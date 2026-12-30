using System.IO;
using System.Xml.Linq;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Order;
using KbinXml.Net;

namespace WriteBenchmark;

[Config(typeof(VersionComparisonConfig))]
[Orderer(SummaryOrderPolicy.FastestToSlowest)]
[MemoryDiagnoser]
public class MultiThreadComparisonBetweenLibsTask
{
    private byte[] _kbin = null!;
    private XDocument _linq = null!;

    [GlobalSetup]
    public void Setup()
    {
        _kbin = KbinConverter.Write(File.ReadAllText(@"data/small.xml"), KnownEncodings.UTF8);
        _linq = KbinConverter.ReadXmlLinq(_kbin);
    }

    [Benchmark]
    public object? WriteLinq_32ThreadsX160()
    {
        return MultiThreadUtils.DoMultiThreadWork(_ =>
        {
            return KbinConverter.Write(_linq, KnownEncodings.UTF8);
        }, 32, 5);
    }
}
