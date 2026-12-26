#nullable enable

using System;
using System.Linq;
using System.Threading.Tasks;

using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Wslc;
using GoldBull.Berth.Tests.Runtimes.Docker;

using Xunit;

namespace GoldBull.Berth.Tests.Runtimes.Wslc;

/// <summary>
/// Covers the <c>wslc</c> runtime without an engine.
/// </summary>
public sealed class WslcRuntimeTest
{
	/// <summary>
	/// The runtime is registered under its name.
	/// </summary>
	[Fact]
	public void DefaultRegistryCreatesTheRuntime()
	{
		IContainerRuntime runtime = RuntimeRegistry.Default.Create("WSLC", new FakeCliRunner());

		Assert.Equal("wslc", runtime.Name);
		Assert.Equal(RuntimeCapabilities.None, runtime.Capabilities);
	}

	/// <summary>
	/// The version and the facts come from <c>wslc</c> itself.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task SystemOperationsReadTheRecordedOutput()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success(Recorded.Text("version.json")), FakeCliRunner.Success(Recorded.Text("info.json")));
		IRuntimeSystemOperations system = new WslcRuntime(runner).System;

		Models.VersionResponse version = await system.GetVersionAsync(TestContext.Current.CancellationToken);
		Models.SystemInfoResponse info = await system.GetInfoAsync(TestContext.Current.CancellationToken);

		Assert.Equal("3.0.5.0", version.APIVersion);
		Assert.Equal("linux", version.Os);
		Assert.Equal("3.0.5", info.ServerVersion);
		Assert.Equal("6.18.58.1-1", info.KernelVersion);
		Assert.Equal("https://index.docker.io/v1/", info.IndexServerAddress);
		Assert.Equal(
			["wslc version --format json", "wslc info --format json"],
			runner.Commands.Select(command => $"{command.FileName} {string.Join(' ', command.Arguments)}"));
		Assert.False(await system.IsWindowsEngineAsync(TestContext.Current.CancellationToken));
	}
}
