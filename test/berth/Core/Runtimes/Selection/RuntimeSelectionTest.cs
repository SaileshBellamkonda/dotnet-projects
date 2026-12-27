#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Selection;
using GoldBull.Berth.Runtimes.Wsl;
using GoldBull.Berth.Runtimes.Wslc;

using Microsoft.Extensions.Logging;

using Xunit;

namespace GoldBull.Berth.Tests.Runtimes.Selection;

/// <summary>
/// Covers the choice of runtime with stand-ins for the probes, and the probes that must not make anything.
/// </summary>
public sealed class RuntimeSelectionTest
{
	private readonly List<string> _probed = [];

	private readonly Recording _log = new();

	/// <summary>
	/// The first runtime of the host that works is taken, and nothing after it is asked.
	/// </summary>
	/// <param name="isWindows">Whether the host is Windows.</param>
	/// <param name="working">The runtimes that work.</param>
	/// <param name="expected">The chosen runtime.</param>
	/// <param name="probed">The runtimes asked, in order.</param>
	[Theory]
	[InlineData(false, "docker nerdctl", "docker", "docker")]
	[InlineData(false, "nerdctl", "nerdctl", "docker nerdctl")]
	[InlineData(true, "wslc wsl windows", "wslc", "wslc")]
	[InlineData(true, "wsl", "wsl", "wslc wsl")]
	public void FirstWorkingRuntimeIsChosen(bool isWindows, string working, string expected, string probed)
	{
		ArgumentNullException.ThrowIfNull(probed);

		RuntimeSelection selection = Selection(isWindows, working);

		Assert.Equal(expected, selection.LinuxRuntime);
		Assert.Equal(expected, selection.LinuxRuntime);
		Assert.Equal(probed.Split(' '), _probed);
		Assert.Contains($"the {expected} runtime", Assert.Single(_log.Messages), StringComparison.Ordinal);
	}

	/// <summary>
	/// The reason of a second choice says why the first one is not used.
	/// </summary>
	[Fact]
	public void ReasonNamesWhatWasPassedOver()
	{
		_ = Selection(isWindows: true, "wsl").LinuxRuntime;

		Assert.Contains("wslc: not here", Assert.Single(_log.Messages), StringComparison.Ordinal);
	}

	/// <summary>
	/// Without a runtime the error names what was asked, on each kind of host.
	/// </summary>
	/// <param name="isWindows">Whether the host is Windows.</param>
	/// <param name="first">The first runtime asked.</param>
	/// <param name="second">The second runtime asked.</param>
	[Theory]
	[InlineData(false, "docker", "nerdctl")]
	[InlineData(true, "wslc", "wsl")]
	public void NoRuntimeFailsAndNamesTheProbes(bool isWindows, string first, string second)
	{
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Selection(isWindows, string.Empty).LinuxRuntime);

		Assert.Contains($"{first}: not here; {second}: not here", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("WithRuntime", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// A Windows host with only a Windows engine has no runtime for Linux containers, and the error says what it has.
	/// </summary>
	[Fact]
	public void WindowsEngineDoesNotRunLinuxContainers()
	{
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Selection(isWindows: true, "windows").LinuxRuntime);

		Assert.Contains("WithRuntime(\"windows\")", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Windows containers are supported where a Windows engine answers, and a Linux host is not asked for one.
	/// </summary>
	/// <param name="isWindows">Whether the host is Windows.</param>
	/// <param name="working">The runtimes that work.</param>
	/// <param name="expected">Whether Windows containers are supported.</param>
	[Theory]
	[InlineData(true, "windows", true)]
	[InlineData(true, "wslc", false)]
	[InlineData(false, "docker windows", false)]
	public void WindowsContainersFollowTheWindowsEngine(bool isWindows, string working, bool expected)
	{
		Assert.Equal(expected, Selection(isWindows, working).SupportsWindowsContainers);
		Assert.Equal(isWindows ? ["windows"] : Array.Empty<string>(), _probed);
	}

	/// <summary>
	/// Why a Windows engine does not answer is logged, since the answer to the question is only yes or no.
	/// </summary>
	[Fact]
	public void FailedWindowsProbeIsLogged()
	{
		Assert.False(Selection(isWindows: true, "wslc").SupportsWindowsContainers);
		Assert.Equal("No Windows engine answers: not here", Assert.Single(_log.Messages));
	}

	/// <summary>
	/// A named runtime, by the caller or by <c>BERTH_RUNTIME</c>, is described without a search.
	/// </summary>
	[Fact]
	public void NamedRuntimeIsNotSearchedFor()
		=> Assert.Equal("wslc", RuntimeProvider.ResolveName("wslc"));

	/// <summary>
	/// Asking whether WSL works makes and downloads nothing.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ProbeOfWslMakesNoDistribution()
	{
		Recorder wsl = new();
		IContainerRuntime runtime = new WslRuntime(wsl);

		await runtime.ProbeAsync(TestContext.Current.CancellationToken);

		Assert.Equal(["--status"], Assert.Single(wsl.Commands).Arguments);
	}

	/// <summary>
	/// The probe of <c>wslc</c> needs a session, which its version does not.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ProbeOfWslcListsContainers()
	{
		Recorder wslc = new();
		IContainerRuntime runtime = new WslcRuntime(wslc);

		await runtime.ProbeAsync(TestContext.Current.CancellationToken);

		Assert.Equal("list", Assert.Single(wslc.Commands).Arguments[0]);
	}

	private RuntimeSelection Selection(bool isWindows, string working)
		=> new(
			isWindows,
			name =>
			{
				_probed.Add(name);
				return working.Split(' ').Contains(name) ? null : new InvalidOperationException("not here");
			},
			_log);

	private sealed class Recording : ILogger
	{
		public List<string> Messages { get; } = [];

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> Messages.Add(formatter(state, exception));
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
