// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;
using GoldBull.NetTiller.Testing.Contracts;

namespace GoldBull.NetTiller.TestKit.Adapters;

/// <summary>
/// The xunit entry point of <see cref="SshChannelProviderContractScenarios"/>: derive a test class in the test project of an <see cref="ISshChannelProvider"/> implementation, supply its harness, and
/// every scenario of the channel provider contract runs against that implementation as a test of the same name.
/// </summary>
/// <remarks>
/// A scenario the device behind the harness cannot exercise (no separate standard error, no signal report, no TCP service to forward to) is reported as skipped with the reason. Every scenario opens
/// its own connection, so a derived class that shares a server across tests must be in a collection that runs them one after the other.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class SshChannelProviderContractTests
{
	/// <summary>Creates the harness of the implementation under test for one scenario.</summary>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the harness; it is disposed after the scenario.</returns>
	protected abstract ValueTask<ISshChannelProviderContractHarness> CreateHarnessAsync();

	/// <summary>ISshChannelProvider.Capabilities: they do not change during the life of the lease, and MaxConcurrentChannels is the budget of the connection (the shell included).</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Capabilities_AreStable_AndMatchTheBudget() => RunAsync(nameof(Capabilities_AreStable_AndMatchTheBudget));

	/// <summary>OpenExecAsync: standard output, an empty error stream, the exit status and Kind, known when the channel ends.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Exec_ReturnsOutputAndExitStatus() => RunAsync(nameof(Exec_ReturnsOutputAndExitStatus));

	/// <summary>ISshChannel.ErrorStream carries the standard error of a command, apart from the standard output.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Exec_SeparatesStandardError() => RunAsync(nameof(Exec_SeparatesStandardError));

	/// <summary>ISshChannel.CompleteWritingAsync: ends the writing direction and keeps reading; twice is harmless; writing afterwards fails.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Exec_StandardInput_ReachesTheCommand_AndCompleteWritingEndsIt() => RunAsync(nameof(Exec_StandardInput_ReachesTheCommand_AndCompleteWritingEndsIt));

	/// <summary>SshChannelExit.ExitSignal: the name of the signal without the SIG prefix, and no exit status.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Exec_ReportsTheSignalThatEndedTheCommand() => RunAsync(nameof(Exec_ReportsTheSignalThatEndedTheCommand));

	/// <summary>ISshChannelProvider: implementations must be safe for concurrent opens, and channels do not mix their output.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Exec_ConcurrentOpens_AreIndependent() => RunAsync(nameof(Exec_ConcurrentOpens_AreIndependent));

	/// <summary>OpenDirectTcpIpAsync: a TCP connection from the device carries bytes both ways; it has no error stream and no exit status.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task DirectTcpIp_CarriesBytesBothWays() => RunAsync(nameof(DirectTcpIp_CarriesBytesBothWays));

	/// <summary>OpenDirectTcpIpAsync: a target the device cannot reach fails the open (a connection or busy failure), or ends the stream without data (or fails the read as a connection failure); it never hangs.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task DirectTcpIp_ToARefusedTarget_EndsTheStream() => RunAsync(nameof(DirectTcpIp_ToARefusedTarget_EndsTheStream));

	/// <summary>A kind the provider cannot open throws DeviceUnsupportedException without touching the network or the budget.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Open_OfAnUnsupportedKind_FailsUnsupported_BeforeAnyNetworkUse() => RunAsync(nameof(Open_OfAnUnsupportedKind_FailsUnsupported_BeforeAnyNetworkUse));

	/// <summary>MaxConcurrentChannels counts the shell; beyond it an open fails at once with DeviceBusyException and never waits; a closed channel frees its slot.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Open_BeyondTheBudget_FailsAtOnce_AndAClosedChannelGivesItsSlotBack() => RunAsync(nameof(Open_BeyondTheBudget_FailsAtOnce_AndAClosedChannelGivesItsSlotBack));

	/// <summary>Concurrent opens respect the budget exactly: the room beside the shell is filled and every other open is refused with DeviceBusyException.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Open_Concurrently_NeverExceedsTheBudget() => RunAsync(nameof(Open_Concurrently_NeverExceedsTheBudget));

	/// <summary>A blank command, an invalid port or host, or invalid SshChannelOptions throw ArgumentException before the network or the budget is used.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Open_WithInvalidArguments_Throws_BeforeTheBudgetIsTouched() => RunAsync(nameof(Open_WithInvalidArguments_Throws_BeforeTheBudgetIsTouched));

	/// <summary>Every open observes its token: a cancelled token throws OperationCanceledException and leaves the budget whole.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Open_WithACancelledToken_ThrowsAndTakesNoSlot() => RunAsync(nameof(Open_WithACancelledToken_ThrowsAndTakesNoSlot));

	/// <summary>ISshChannel.Stream: a read that is cancelled throws OperationCanceledException within a bounded time.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Read_Cancelled_ReturnsWithinOneSecond() => RunAsync(nameof(Read_Cancelled_ReturnsWithinOneSecond));

	/// <summary>SshChannelOptions.MaxBufferedBytes: at the limit the provider closes the channel (its slot comes back) and the next read throws DeviceOutputLimitExceededException; other channels are untouched.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Overflow_ClosesTheChannel_AndTheNextReadReportsTheLimit() => RunAsync(nameof(Overflow_ClosesTheChannel_AndTheNextReadReportsTheLimit));

	/// <summary>ISshChannel.DisposeAsync: bounded, idempotent, and the slot comes back.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Dispose_OfARunningChannel_IsBounded_AndFreesItsSlot() => RunAsync(nameof(Dispose_OfARunningChannel_IsBounded_AndFreesItsSlot));

	/// <summary>Disposal after the connection was closed (the order the owner of a lease uses) never throws and never hangs.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Dispose_AfterTheConnectionWasClosed_NeverThrowsOrHangs() => RunAsync(nameof(Dispose_AfterTheConnectionWasClosed_NeverThrowsOrHangs));

	/// <summary>A connection that is gone throws DeviceConnectionException from every open, at once.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Open_AfterTheConnectionWasClosed_FailsAsAConnectionFailure() => RunAsync(nameof(Open_AfterTheConnectionWasClosed_FailsAsAConnectionFailure));

	private async Task RunAsync(string name)
	{
		ContractScenario<ISshChannelProviderContractHarness> scenario = SshChannelProviderContractScenarios.Find(name);
		await using ISshChannelProviderContractHarness harness = await CreateHarnessAsync();

		try
		{
			await scenario.RunAsync(harness, TestContext.Current.CancellationToken);
		}
		catch (ContractNotApplicableException notApplicable)
		{
			Assert.Skip(notApplicable.Message);
		}
	}
}
