namespace GoldBull.Berth.Tests.Runtimes.Wslc;

/// <summary>
/// Covers the <c>wslc</c> runtime without an engine.
/// </summary>
public sealed class WslcRuntimeTest
{
	/// <summary>
	/// The runtime states that it has none of the optional capabilities.
	/// </summary>
	[Fact]
	public void RuntimeHasNoOptionalCapabilities()
	{
		Assert.Equal(RuntimeCapabilities.None, new WslcRuntime(new FakeCliRunner()).Capabilities);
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
