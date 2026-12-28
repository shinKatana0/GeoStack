using System.Diagnostics;
using System.IO;
using Xunit;

namespace GeoStack.Tests;

public sealed class ExchangeContractTests
{
    [Fact]
    public async Task PinnedSyntheticExchangeCorpusConforms()
    {
        var root = Environment.GetEnvironmentVariable("GEOSTACK_ROOT") ?? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var start = new ProcessStartInfo("python") { WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(Path.Combine(root, "docs/integration/v1/run.py"));
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.True(process.ExitCode == 0, await output + await error);
    }
}
