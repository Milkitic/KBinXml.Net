using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Environments;
using BenchmarkDotNet.Jobs;

namespace WriteBenchmark;

internal sealed class VersionComparisonConfig : ManualConfig
{
    public VersionComparisonConfig()
    {
#if !NETCOREAPP
        var baseJob = Job.Default.WithRuntime(ClrRuntime.Net48);
#else
        var baseJob = Job.Default.WithRuntime(CoreRuntime.Core10_0);
#endif
        AddJob(baseJob.WithId("Current").AsBaseline());
        AddJob(baseJob.WithId("v2.1.0").WithMsBuildArguments("/p:KbinVersion=2.1.0"));
        AddJob(baseJob.WithId("v2.0.0").WithMsBuildArguments("/p:KbinVersion=2.0.0"));
        AddJob(baseJob.WithId("v1.1.0").WithMsBuildArguments("/p:KbinVersion=1.1.0"));
        AddJob(baseJob.WithId("v1.0.0").WithMsBuildArguments("/p:KbinVersion=1.0.0"));
        HideColumns(Column.Arguments);
    }
}
