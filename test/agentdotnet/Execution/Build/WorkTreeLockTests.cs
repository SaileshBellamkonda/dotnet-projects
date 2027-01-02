// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Processes;

namespace GoldBull.AgentDotNet.Execution.Build;

/// <summary>
/// Tests for <see cref="WorkTreeLock"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkTreeLockTests : IDisposable
{
	private readonly FakeProgram _fake = new();

	public void Dispose() => _fake.Dispose();

	[Fact]
	public async Task AcquireAsync_LockFileThatNobodyHolds_IsTaken()
	{
		// What a holder that crashed leaves behind.
		(await AcquireAsync(new ExecutionSettings())).Dispose();

		using WorkTreeLock again = await AcquireAsync(new ExecutionSettings { LockWait = TimeSpan.Zero });

		Assert.Null(again.Failure);
		Assert.False(again.Waited);
	}

	[Fact]
	public async Task AcquireAsync_CancelledWhileWaiting_Throws()
	{
		using WorkTreeLock held = await AcquireAsync(new ExecutionSettings());
		using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

		ExecutionSettings settings = new() { Notice = _ => source.Cancel() };

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => WorkTreeLock.AcquireAsync(_fake.Folder, settings, source.Token));
	}

	[Fact]
	public async Task AcquireAsync_HeldByTheStartingCommand_FailsWithoutWaiting()
	{
		using WorkTreeLock held = await AcquireAsync(new ExecutionSettings());
		bool waited = false;

		using WorkTreeLock nested = await WorkTreeLock.AcquireAsync(
			_fake.Folder,
			new ExecutionSettings { Notice = _ => waited = true },
			WorkTreeLock.Inherit(null),
			TestContext.Current.CancellationToken);

		Assert.Contains("started by an agentdotnet command", nested.Failure, StringComparison.Ordinal);
		Assert.False(waited);
	}

	[Fact]
	public async Task RunDotnetAsync_WhileALockIsHeld_TellsTheProcess()
	{
		using WorkTreeLock held = await AcquireAsync(new ExecutionSettings());
		string variable = WorkTreeLock.HELD_VARIABLE;
		ExecutionSettings settings = new() { CommandPrefix = _fake.Write($"printenv {variable}", $"echo %{variable}%") };

		ProcessResult result = await new ProcessRunner(settings)
			.RunDotnetAsync([], _fake.Folder, _fake.File("run.log"), cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal(0, result.ExitCode);
		Assert.Contains("build.lock", await File.ReadAllTextAsync(_fake.File("run.log"), TestContext.Current.CancellationToken), StringComparison.Ordinal);
	}

	private Task<WorkTreeLock> AcquireAsync(ExecutionSettings settings)
		=> WorkTreeLock.AcquireAsync(_fake.Folder, settings, TestContext.Current.CancellationToken);
}
