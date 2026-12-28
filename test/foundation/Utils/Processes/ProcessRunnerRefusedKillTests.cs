// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;
using System.Diagnostics;

namespace GoldBull.Utils.Processes;

/// <summary>
/// Tests what <see cref="ProcessRunner"/> says about a program that refuses to be killed, as one that changed its user does.
/// A test cannot start such a program, so the kill is replaced by one that throws what the system would.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ProcessRunnerRefusedKillTests : IDisposable
{
	// "exec" so that the identifier written is the only process to stop afterwards.
	private const string SLEEP_SHELL = """echo "$$" > "$1.tmp"; mv "$1.tmp" "$1"; exec sleep 120""";

	private const string SLEEP_POWER_SHELL = """
		Set-Content -Path "$($args[0]).tmp" -Value "$PID"
		Move-Item "$($args[0]).tmp" $args[0]
		Start-Sleep 120
		""";

	private readonly ProcessRunnerTestScripts _scripts = new();
	private readonly string _processes;

	public ProcessRunnerRefusedKillTests() => _processes = Path.Combine(_scripts.Directory, "pids");

	/// <summary>A canceled run must not claim that the program has ended.</summary>
	[Fact]
	public async Task RunAsync_CanceledAndTheKillIsRefused_SaysTheProgramWasNotEnded()
	{
		using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		Task<ProcessRunResult> run = ProcessRunner.RunAsync(_scripts.Script(SLEEP_SHELL, SLEEP_POWER_SHELL, [_processes]), Refuse, source.Token);
		int program = (await ProcessRunnerTestScripts.ReadProcessIdsAsync(_processes, TestContext.Current.CancellationToken).ConfigureAwait(true))[0];
		try
		{
			await source.CancelAsync().ConfigureAwait(true);

			ProcessNotEndedException failure = await Assert.ThrowsAsync<ProcessNotEndedException>(() => run).ConfigureAwait(true);

			Assert.Equal(program, failure.ProcessId);
		}
		finally
		{
			ProcessRunnerTestScripts.Stop(program);
		}
	}

	/// <summary>
	/// A timeout ends the same way, also when the output fails too: that the program may still run matters more than what
	/// was lost of its output.
	/// </summary>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RunAsync_TimedOutAndTheKillIsRefused_SaysTheProgramWasNotEnded(bool outputFails)
	{
		using ClosedStream target = new();
		string shell = outputFails ? "printf lost; " + SLEEP_SHELL : SLEEP_SHELL;
		string powerShell = outputFails ? "[Console]::Out.Write('lost')\n" + SLEEP_POWER_SHELL : SLEEP_POWER_SHELL;
		Task<ProcessRunResult> run = ProcessRunner.RunAsync(
			_scripts.Script(shell, powerShell, [_processes], timeout: TimeSpan.FromSeconds(10), target: outputFails ? target : null),
			Refuse,
			TestContext.Current.CancellationToken);
		try
		{
			await Assert.ThrowsAsync<ProcessNotEndedException>(() => run).ConfigureAwait(true);
		}
		finally
		{
			StopProgram();
		}
	}

	/// <summary>A descendant that refuses does not keep the program from being killed.</summary>
	[Fact]
	public async Task RunAsync_OnlyTheTreeKillIsRefused_KillsTheProgram()
	{
		ProcessRunResult result = await ProcessRunner.RunAsync(
			_scripts.Script(SLEEP_SHELL, SLEEP_POWER_SHELL, [_processes], timeout: TimeSpan.FromSeconds(2)),
			static (process, entireTree) =>
			{
				if (entireTree)
				{
					throw new AggregateException(new Win32Exception(1));
				}

				process.Kill();
			},
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(result.TimedOut);
		Assert.Equal(ProcessStop.Killed, result.Stop);
	}

	public void Dispose() => _scripts.Dispose();

	// What the system throws when this user may not signal the process.
	private static void Refuse(Process process, bool entireTree) => throw new Win32Exception(1);

	private void StopProgram()
	{
		if (File.Exists(_processes))
		{
			ProcessRunnerTestScripts.Stop(int.Parse(File.ReadAllText(_processes).Trim(), System.Globalization.CultureInfo.InvariantCulture));
		}
	}

	/// <summary>A target that takes nothing.</summary>
	private sealed class ClosedStream : MemoryStream
	{
		public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
			=> ValueTask.FromException(new IOException("The target is closed."));
	}
}
