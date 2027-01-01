// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using GoldBull.AgentDotNet.Execution.Processes;

namespace GoldBull.AgentDotNet.Execution.Build;

/// <summary>
/// Tests for <see cref="ProcessRunner"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ProcessRunnerTests : IDisposable
{
	private readonly FakeProgram _fake = new();

	public void Dispose() => _fake.Dispose();

	[Fact]
	public async Task RunDotnetAsync_PrefixAndCap_ReachTheProgram()
	{
		ProcessRunner runner = _fake.Runner(
			"""
			echo "args $*"
			echo "cap $DOTNET_PROCESSOR_COUNT"
			echo "sdk [$MSBuildSDKsPath$MSBUILD_EXE_PATH$MSBuildExtensionsPath]"
			exit 3
			""",
			"""
			echo args %*
			echo cap %DOTNET_PROCESSOR_COUNT%
			echo sdk [%MSBuildSDKsPath%%MSBUILD_EXE_PATH%%MSBuildExtensionsPath%]
			exit /b 3
			""",
			maxParallelism: 3);

		ProcessResult result = await RunAsync(runner);

		Assert.Equal(3, result.ExitCode);
		Assert.Null(result.Failure);
		string[] lines = await File.ReadAllLinesAsync(_fake.Log, TestContext.Current.CancellationToken);
		Assert.Contains("args dotnet build thing", lines);
		Assert.Contains("cap 3", lines);
		Assert.Contains("sdk []", lines);
	}

	[Fact]
	public async Task RunDotnetAsync_MuchOutputOnBothStreams_IsAllLogged()
	{
		ProcessRunner runner = _fake.Runner(
			"""
			i=0
			while [ $i -lt 5000 ]; do
			echo "out 0123456789012345678901234567890123456789"
			echo "err 0123456789012345678901234567890123456789" >&2
			i=$((i+1))
			done
			""",
			"""
			for /l %%i in (1,1,5000) do (
			echo out 0123456789012345678901234567890123456789
			echo err 0123456789012345678901234567890123456789 1>&2
			)
			""");

		ProcessResult result = await RunAsync(runner);

		Assert.Equal(0, result.ExitCode);
		string[] lines = await File.ReadAllLinesAsync(_fake.Log, TestContext.Current.CancellationToken);
		Assert.Equal(5000, lines.Count(static line => line.StartsWith("out ", StringComparison.Ordinal)));
		Assert.Equal(5000, lines.Count(static line => line.StartsWith("err ", StringComparison.Ordinal)));
	}

	[Fact]
	public async Task RunDotnetAsync_ChildThatKeepsTheOutputOpen_DoesNotBlockTheRun()
	{
		ProcessRunner runner = _fake.Runner(
			"""
			sleep 30 &
			echo done
			""",
			"""
			start /b ping -n 30 127.0.0.1
			echo done
			""");
		Stopwatch watch = Stopwatch.StartNew();

		ProcessResult result = await RunAsync(runner);

		Assert.Equal(0, result.ExitCode);
		Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), watch.Elapsed.ToString());
	}

	[Fact]
	public async Task RunDotnetAsync_Deadline_KillsTheProcessTree()
	{
		ProcessRunner runner = MarkerWriter();

		ProcessResult result = await runner.RunDotnetAsync(["build"], _fake.Folder, _fake.Log, TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

		Assert.Null(result.ExitCode);
		Assert.NotEmpty(result.Failure!);
		await Task.Delay(TimeSpan.FromSeconds(7), TestContext.Current.CancellationToken);
		Assert.False(File.Exists(_fake.File("marker")));
	}

	[Fact]
	public async Task RunDotnetAsync_Cancellation_KillsTheProcessTreeAndThrows()
	{
		ProcessRunner runner = MarkerWriter();
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		cancellation.CancelAfter(TimeSpan.FromSeconds(1));

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => runner.RunDotnetAsync(["build"], _fake.Folder, _fake.Log, cancellationToken: cancellation.Token));

		await Task.Delay(TimeSpan.FromSeconds(7), TestContext.Current.CancellationToken);
		Assert.False(File.Exists(_fake.File("marker")));
	}

	[Fact]
	public async Task RunDotnetAsync_NoSuchProgram_CouldNotStart()
	{
		ProcessRunner runner = new(new ExecutionSettings { CommandPrefix = ["agentdotnet-no-such-program"] });

		ProcessResult result = await RunAsync(runner);

		Assert.Null(result.ExitCode);
		Assert.Contains("agentdotnet-no-such-program", result.Failure, StringComparison.Ordinal);
	}

	// A child of the program writes the marker some seconds after the run was stopped, unless it was killed too.
	private ProcessRunner MarkerWriter() => _fake.Runner(
		"""
		sh -c 'sleep 5; echo x > marker' &
		wait
		""",
		"""
		cmd /d /c "ping -n 6 127.0.0.1 >nul & echo x > marker"
		""");

	private Task<ProcessResult> RunAsync(ProcessRunner runner)
		=> runner.RunDotnetAsync(["build", "thing"], _fake.Folder, _fake.Log, cancellationToken: TestContext.Current.CancellationToken);
}
