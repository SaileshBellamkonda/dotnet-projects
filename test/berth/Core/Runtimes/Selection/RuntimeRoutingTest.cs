#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Docker;
using GoldBull.Berth.Runtimes.Selection;
using GoldBull.Berth.Runtimes.Wslc;

using Microsoft.Extensions.Logging;

using Xunit;

namespace GoldBull.Berth.Tests.Runtimes.Selection;

/// <summary>
/// Covers the move of containers that <c>wslc</c> cannot run to <c>wsl</c>, with stand-ins for the commands.
/// </summary>
public sealed class RuntimeRoutingTest
{
	private readonly Recorder _runner = new();

	private readonly Recording _log = new();

	/// <summary>
	/// Privileged mode, extra hosts, a cgroup namespace and the pause opt-in are what move a container.
	/// </summary>
	[Fact]
	public void ReasonsNameWhatWslcCannotDo()
	{
		GoldBull.Berth.Models.CreateContainerParameters parameters = new()
		{
			HostConfig = new() { Privileged = true, ExtraHosts = ["a:127.0.0.1"], CgroupnsMode = "host" },
		};

		Assert.Equal(["HostConfig.Privileged", "HostConfig.ExtraHosts", "HostConfig.CgroupnsMode", RuntimeRouting.Pause], RuntimeRouting.GetReasons(parameters, pauseSupport: true));
		Assert.Empty(RuntimeRouting.GetReasons(new() { HostConfig = new() }, pauseSupport: false));
	}

	/// <summary>
	/// A <c>wslc</c> container with a reason goes to <c>wsl</c>, and the log warns about policy.
	/// </summary>
	[Fact]
	public void WslcContainerWithReasonGoesToWsl()
	{
		IContainerRuntime wsl = DockerEngineEnvironment.CreateRuntime(_runner);

		IContainerRuntime runtime = RuntimeRouting.Route(new WslcRuntime(_runner), ["HostConfig.Privileged"], static _ => null, _ => wsl, _log);

		Assert.Same(wsl, runtime);
		(LogLevel level, string message) = Assert.Single(_log.Entries);
		Assert.Equal(LogLevel.Warning, level);
		Assert.Contains("HostConfig.Privileged", message, StringComparison.Ordinal);
		Assert.Contains("registry policy", message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Without a reason a container stays, and a container of another runtime stays whatever it needs.
	/// </summary>
	[Fact]
	public void OtherContainersStay()
	{
		IContainerRuntime wslc = new WslcRuntime(_runner);
		IContainerRuntime docker = DockerEngineEnvironment.CreateRuntime(_runner);

		Assert.Same(wslc, RuntimeRouting.Route(wslc, [], Fail, FailToGet, _log));
		Assert.Same(docker, RuntimeRouting.Route(docker, ["HostConfig.Privileged"], Fail, FailToGet, _log));
		Assert.Empty(_log.Entries);

		static Exception? Fail(string name) => throw new InvalidOperationException(name);

		static IContainerRuntime FailToGet(string name) => throw new InvalidOperationException(name);
	}

	/// <summary>
	/// Without WSL the error names the setting and why WSL cannot be used.
	/// </summary>
	[Fact]
	public void UnavailableWslFailsAndNamesTheSetting()
	{
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
			() => RuntimeRouting.Route(new WslcRuntime(_runner), ["HostConfig.ExtraHosts"], static _ => new InvalidOperationException("no WSL"), static _ => null!, _log));

		Assert.Contains("HostConfig.ExtraHosts", exception.Message, StringComparison.Ordinal);
		Assert.Contains("no WSL", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// An image built on <c>wslc</c> is saved there and loaded on the engine of the container; any other is not moved.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task BuiltImageIsMovedWithSaveAndLoad()
	{
		const string Image = "localhost/routing-test:1";
		IContainerRuntime target = DockerEngineEnvironment.CreateRuntime(_runner);
		RuntimeRouting.Built(Image, new WslcRuntime(_runner));

		await RuntimeRouting.MoveImageAsync("localhost/never-built:1", target, TestContext.Current.CancellationToken);
		Assert.Empty(_runner.Commands);

		await RuntimeRouting.MoveImageAsync(Image, target, TestContext.Current.CancellationToken);

		Assert.Equal(2, _runner.Commands.Count);
		Assert.Equal("save", _runner.Commands[0].Arguments[0]);
		Assert.Equal(Image, _runner.Commands[0].Arguments[^1]);
		Assert.Equal(["image", "load"], _runner.Commands[1].Arguments);
		Assert.False(File.Exists(_runner.Commands[0].Arguments[2]));
	}

	/// <summary>
	/// A volume is used by the containers of one engine only.
	/// </summary>
	[Fact]
	public void VolumeWantedOnBothEnginesFails()
	{
		EngineClaim claim = new();
		claim.Claim("data", "wslc");
		claim.Claim("data", "wslc");

		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => claim.Claim("data", "wsl"));
		Assert.Contains("data", exception.Message, StringComparison.Ordinal);

		claim.Release();
		claim.Claim("data", "wsl");
	}

	/// <summary>
	/// Pausing on <c>wslc</c> fails and names the opt-in.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task PauseOnWslcNamesTheOptIn()
	{
		WslcRuntime wslc = new(_runner);

		NotSupportedException pause = await Assert.ThrowsAsync<NotSupportedException>(() => wslc.Containers.PauseAsync("c", TestContext.Current.CancellationToken));
		NotSupportedException unpause = await Assert.ThrowsAsync<NotSupportedException>(() => wslc.Containers.UnpauseAsync("c", TestContext.Current.CancellationToken));

		Assert.Contains("WithPauseSupport()", pause.Message, StringComparison.Ordinal);
		Assert.Contains("WithPauseSupport()", unpause.Message, StringComparison.Ordinal);
	}

	private sealed class Recording : ILogger
	{
		public List<(LogLevel Level, string Message)> Entries { get; } = [];

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> Entries.Add((logLevel, formatter(state, exception)));
	}

	private sealed class Recorder : ICliRunner
	{
		public List<CliCommand> Commands { get; } = [];

		public Task<int> RunAsync(CliCommand command, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default)
		{
			Commands.Add(command);
			return Task.FromResult(0);
		}
	}
}
