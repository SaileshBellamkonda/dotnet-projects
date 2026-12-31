// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;
using System.Diagnostics;

namespace GoldBull.Utils.Processes;

/// <summary>Tests how <see cref="ProcessRunner"/> ends a program that does not end by itself.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ProcessRunnerStopTests : IDisposable
{
	/// <summary>A script that starts a child, writes both process identifiers and waits.</summary>
	private const string TREE_SHELL = """sleep 120 & echo "$$ $!" > "$1.tmp"; mv "$1.tmp" "$1"; wait""";

	private const string TREE_POWER_SHELL = """
		$child = Start-Process -PassThru -NoNewWindow powershell.exe '-NoProfile -Command Start-Sleep 120'
		Set-Content -Path "$($args[0]).tmp" -Value "$PID $($child.Id)"
		Move-Item "$($args[0]).tmp" $args[0]
		Start-Sleep 120
		""";

	// Costs nothing where the program and its children end when asked, so it is far longer than a loaded machine needs.
	private static readonly TimeSpan _generousGrace = TimeSpan.FromSeconds(60);

	private readonly ProcessRunnerTestScripts _scripts = new();

	/// <summary>Verifies that a timeout ends the program and its child and is reported in the result.</summary>
	[Fact]
	public async Task RunAsync_Timeout_KillsTheTreeAndSaysSo()
	{
		string processes = Path.Combine(_scripts.Directory, "pids");

		(ProcessRunResult result, _) = await RunToTimeoutAsync(
			timeout => _scripts.Script(TREE_SHELL, TREE_POWER_SHELL, [processes], timeout: timeout),
			processes).ConfigureAwait(true);

		Assert.True(result.TimedOut);
		Assert.Equal(ProcessStop.Killed, result.Stop);
		await AssertEndedAsync(processes).ConfigureAwait(true);
	}

	/// <summary>Verifies that a cancellation ends the program and its child and throws.</summary>
	[Fact]
	public async Task RunAsync_Canceled_KillsTheTreeAndThrows()
	{
		string processes = Path.Combine(_scripts.Directory, "pids");

		await CancelOnceReadyAsync(_scripts.Script(TREE_SHELL, TREE_POWER_SHELL, [processes]), processes).ConfigureAwait(true);

		await AssertEndedAsync(processes).ConfigureAwait(true);
	}

	/// <summary>Verifies that a call that is already canceled starts nothing.</summary>
	[Fact]
	public async Task RunAsync_AlreadyCanceled_StartsNothing()
	{
		string marker = Path.Combine(_scripts.Directory, "ran");

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ProcessRunner.RunAsync(
			_scripts.Script(""": > "$1" """, "Set-Content -Path $args[0] -Value x", [marker]),
			new CancellationToken(canceled: true))).ConfigureAwait(true);

		Assert.False(File.Exists(marker));
	}

	/// <summary>
	/// Verifies that the run ends with the output of the program when a child that outlives it keeps the pipes open. The
	/// result is marked, since the child could still have written.
	/// </summary>
	[Fact]
	public async Task RunAsync_ChildKeepsThePipesOpen_ReturnsWhenTheProgramEnds()
	{
		string processes = Path.Combine(_scripts.Directory, "pids");
		long started = Stopwatch.GetTimestamp();

		ProcessRunResult result = await ProcessRunner.RunAsync(
			_scripts.Script(
				"""sleep 120 & echo "$!" > "$1"; printf done""",
				"""
				$child = Start-Process -PassThru -NoNewWindow powershell.exe '-NoProfile -Command Start-Sleep 120'
				Set-Content -Path $args[0] -Value $child.Id
				[Console]::Out.Write('done')
				""",
				[processes],
				timeout: TimeSpan.FromMinutes(3)),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		TimeSpan elapsed = Stopwatch.GetElapsedTime(started);
		int[] child = await ProcessRunnerTestScripts.ReadProcessIdsAsync(processes, TestContext.Current.CancellationToken).ConfigureAwait(true);
		ProcessRunnerTestScripts.Stop(child[0]);

		// Well before the child ends, so the run did not wait for it.
		Assert.True(elapsed < TimeSpan.FromSeconds(90), $"The run took {elapsed}.");
		Assert.Equal("done", result.StandardOutput);
		Assert.Equal(0, result.ExitCode);
		Assert.False(result.TimedOut);
		Assert.True(result.Truncated);
	}

	/// <summary>Verifies that a program that handles the interrupt stops by itself and that what it writes meanwhile is kept.</summary>
	[Fact]
	public async Task RunAsync_TimeoutOfAProgramThatStops_IsGraceful()
	{
		SkipOnWindows();
		string processes = Path.Combine(_scripts.Directory, "pids");

		(ProcessRunResult result, _) = await RunToTimeoutAsync(
			timeout => _scripts.Script(
				"""sleep 120 & child=$!; trap 'kill $child; printf stopped; exit 5' INT; echo "$$ $child" > "$1.tmp"; mv "$1.tmp" "$1"; wait""",
				string.Empty,
				[processes],
				timeout: timeout,
				stopGracePeriod: _generousGrace),
			processes).ConfigureAwait(true);

		Assert.True(result.TimedOut);
		Assert.Equal(ProcessStop.Graceful, result.Stop);
		Assert.Equal(5, result.ExitCode);
		Assert.Equal("stopped", result.StandardOutput);
		await AssertEndedAsync(processes).ConfigureAwait(true);
	}

	/// <summary>Verifies that a child that a stopped program leaves behind is killed once the grace period ends.</summary>
	[Fact]
	public async Task RunAsync_ProgramThatStopsAndLeavesAChild_HasTheChildKilled()
	{
		// Only Linux tells which children a program left behind once it has ended.
		Assert.SkipUnless(OperatingSystem.IsLinux(), "Children left behind are found on Linux only.");
		string processes = Path.Combine(_scripts.Directory, "pids");
		string cleanedUp = Path.Combine(_scripts.Directory, "cleaned-up");

		// The whole grace period passes here, since the child never ends by itself.
		await CancelOnceReadyAsync(
			_scripts.Script(
				"""trap 'echo done > "$2"; exit 0' INT; sleep 120 & echo "$$ $!" > "$1.tmp"; mv "$1.tmp" "$1"; wait""",
				string.Empty,
				[processes, cleanedUp],
				stopGracePeriod: TimeSpan.FromSeconds(15)),
			processes).ConfigureAwait(true);

		Assert.True(File.Exists(cleanedUp));
		await AssertEndedAsync(processes).ConfigureAwait(true);
	}

	/// <summary>Verifies that a program that ignores the interrupt is killed with its child after the grace period.</summary>
	[Fact]
	public async Task RunAsync_TimeoutOfAProgramThatIgnoresTheInterrupt_KillsTheTreeAfterTheGracePeriod()
	{
		SkipOnWindows();
		string processes = Path.Combine(_scripts.Directory, "pids");
		TimeSpan gracePeriod = TimeSpan.FromSeconds(2);

		(ProcessRunResult result, TimeSpan timeout) = await RunToTimeoutAsync(
			timeout => _scripts.Script(
				"""trap '' INT; sleep 120 & echo "$$ $!" > "$1.tmp"; mv "$1.tmp" "$1"; wait""",
				string.Empty,
				[processes],
				timeout: timeout,
				stopGracePeriod: gracePeriod),
			processes).ConfigureAwait(true);

		Assert.True(result.TimedOut);
		Assert.Equal(ProcessStop.Killed, result.Stop);
		Assert.True(result.Duration >= timeout + gracePeriod - TimeSpan.FromMilliseconds(500), $"The program ran {result.Duration}.");
		await AssertEndedAsync(processes).ConfigureAwait(true);
	}

	/// <summary>Verifies that a cancellation asks first and throws only once the program has finished stopping.</summary>
	[Fact]
	public async Task RunAsync_CancellationWithAGracePeriod_ThrowsAfterTheProgramStopped()
	{
		SkipOnWindows();
		string processes = Path.Combine(_scripts.Directory, "pids");
		string cleanedUp = Path.Combine(_scripts.Directory, "cleaned-up");

		await CancelOnceReadyAsync(
			_scripts.Script(
				"""trap 'sleep 1; head -c 1000000 /dev/zero; echo done > "$2"; kill $child; exit 0' INT; sleep 120 & child=$!; echo "$$ $child" > "$1.tmp"; mv "$1.tmp" "$1"; wait""",
				string.Empty,
				[processes, cleanedUp],
				stopGracePeriod: _generousGrace),
			processes).ConfigureAwait(true);

		Assert.True(File.Exists(cleanedUp));
		await AssertEndedAsync(processes).ConfigureAwait(true);
	}

	/// <summary>
	/// Verifies that the longest timeout and grace period a request may have work. Both become the delay of a token source,
	/// the grace period only after the program was asked to stop.
	/// </summary>
	[Fact]
	public async Task RunAsync_LongestTimeoutAndGrace_EndAProgramThatIsCanceled()
	{
		SkipOnWindows();
		string processes = Path.Combine(_scripts.Directory, "pids");
		TimeSpan longest = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

		// The script ends its child when asked to stop, or the runner would wait for the child as long as the grace period.
		await CancelOnceReadyAsync(
			_scripts.Script(
				"""sleep 120 & child=$!; trap 'kill $child; exit 0' INT; echo "$$ $child" > "$1.tmp"; mv "$1.tmp" "$1"; wait""",
				string.Empty,
				[processes],
				timeout: longest,
				stopGracePeriod: longest),
			processes).ConfigureAwait(true);

		await AssertEndedAsync(processes).ConfigureAwait(true);
	}

	/// <summary>Verifies that with a grace period, too, no program or child is left, however the platform ends them.</summary>
	[Fact]
	public async Task RunAsync_TimeoutWithAGracePeriod_EndsTheTree()
	{
		string processes = Path.Combine(_scripts.Directory, "pids");

		(ProcessRunResult result, _) = await RunToTimeoutAsync(
			timeout => _scripts.Script(TREE_SHELL, TREE_POWER_SHELL, [processes], timeout: timeout, stopGracePeriod: TimeSpan.FromSeconds(2)),
			processes).ConfigureAwait(true);

		Assert.True(result.TimedOut);
		Assert.NotEqual(ProcessStop.None, result.Stop);
		await AssertEndedAsync(processes).ConfigureAwait(true);
	}

	/// <summary>
	/// Verifies that a process that ignores the interrupt, as one started in the background of a script does, still stops a
	/// program gently. A program inherits an ignored signal and a shell cannot trap it. The test runs the cancellation test
	/// above once more in a copy of this test process that was started that way.
	/// </summary>
	[Fact]
	public async Task RunAsync_HostThatIgnoresTheInterrupt_StillStopsAProgramGently()
	{
		SkipOnWindows();
		string host = Environment.ProcessPath!;
		string[] assembly = Path.GetFileName(host) == "dotnet" ? [typeof(ProcessRunnerStopTests).Assembly.Location] : [];

		ProcessRunResult result = await ProcessRunner.RunAsync(
			new ProcessRunRequest
			{
				FileName = "/bin/sh",
				Arguments =
				[
					"-c",
					"""trap '' INT; exec "$0" "$@" """,
					host,
					.. assembly,
					"--filter-method",
					"*." + nameof(RunAsync_CancellationWithAGracePeriod_ThrowsAfterTheProgramStopped),
				],
				Environment = Environment.GetEnvironmentVariables().Cast<DictionaryEntry>()
					.ToDictionary(static variable => (string)variable.Key, static variable => (string)variable.Value!),
				Timeout = TimeSpan.FromMinutes(5),
			},
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		// A filter that matches no test is a failure too, with an exit code of its own.
		Assert.True(result.ExitCode == 0, result.StandardOutput + result.StandardError);
	}

	/// <inheritdoc/>
	public void Dispose() => _scripts.Dispose();

	// A script for Windows PowerShell cannot handle Ctrl+Break, and a test host without a console cannot send it.
	private static void SkipOnWindows() => Assert.SkipWhen(OperatingSystem.IsWindows(), "The gentle stop is tested with a Unix signal.");

	private static async Task AssertEndedAsync(string processes)
		=> await ProcessRunnerTestScripts.AssertEndedAsync(
			await ProcessRunnerTestScripts.ReadProcessIdsAsync(processes, TestContext.Current.CancellationToken).ConfigureAwait(false),
			TestContext.Current.CancellationToken).ConfigureAwait(false);

	// A script writes the file of process identifiers once it is ready, so the cancellation never comes before that.
	private static async Task CancelOnceReadyAsync(ProcessRunRequest request, string processes)
	{
		using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		Task<ProcessRunResult> run = ProcessRunner.RunAsync(request, source.Token);
		_ = await ProcessRunnerTestScripts.ReadProcessIdsAsync(processes, TestContext.Current.CancellationToken).ConfigureAwait(false);
		await source.CancelAsync().ConfigureAwait(false);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run).ConfigureAwait(false);
	}

	// A timeout runs from the start of the program. A script that was not ready by then proves nothing, so it gets more time.
	private static async Task<(ProcessRunResult Result, TimeSpan Timeout)> RunToTimeoutAsync(Func<TimeSpan, ProcessRunRequest> request, string processes)
	{
		string printed = string.Empty;
		foreach (int seconds in (int[])[3, 10, 40])
		{
			TimeSpan timeout = TimeSpan.FromSeconds(seconds);
			ProcessRunResult result = await ProcessRunner.RunAsync(request(timeout), TestContext.Current.CancellationToken).ConfigureAwait(false);
			if (File.Exists(processes))
			{
				return (result, timeout);
			}

			printed = result.StandardOutput + result.StandardError;
		}

		throw new TimeoutException($"The script was not ready before any of its timeouts. It printed: {printed}");
	}
}
