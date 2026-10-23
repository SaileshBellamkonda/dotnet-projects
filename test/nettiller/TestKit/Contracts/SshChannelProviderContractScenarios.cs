// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <summary>
/// The scenarios every <see cref="ISshChannelProvider"/> must pass, free of any test framework.
/// </summary>
/// <remarks>
/// <para>
/// The scenarios check the contract as <see cref="ISshChannelProvider"/>, <see cref="ISshChannel"/>, <see cref="SshChannelCapabilities"/> and <see cref="SshChannelOptions"/> document it: the
/// output, error output, exit status and signal of a command; a forwarded TCP connection; a kind the provider cannot open, refused before the network is used; the channel budget, which counts
/// the interactive shell, is never waited for and gives a slot back when a channel closes; the bound on received data, which closes the channel and fails the next read; cancellation within a
/// second; and disposal that is bounded and never throws, also after the connection was closed.
/// </para>
/// <para>
/// An implementation supplies an <see cref="ISshChannelProviderContractHarness"/>. What the device behind it cannot do (a separate standard error, a signal report, a TCP service to forward to)
/// is <see langword="null"/> in its <see cref="ISshChannelContractDevice"/>, and the scenario that needs it ends as not applicable. The set uses no reflection and no test framework; the xunit adapter is
/// <c>SshChannelProviderContractTests</c>.
/// </para>
/// </remarks>
public static partial class SshChannelProviderContractScenarios
{
	/// <summary>Gets the scenarios of the channel provider contract.</summary>
	/// <value>The scenarios, in the order of the contract: what the provider reports, what a channel carries, the limits, closing.</value>
	public static IReadOnlyList<ContractScenario<ISshChannelProviderContractHarness>> All { get; } =
	[
		new("Capabilities_AreStable_AndMatchTheBudget", "ISshChannelProvider.Capabilities: they do not change during the life of the lease, and MaxConcurrentChannels is the budget of the connection (the shell included).", CapabilitiesAreStableAndMatchTheBudgetAsync),
		new("Exec_ReturnsOutputAndExitStatus", "OpenExecAsync: standard output, an empty error stream, the exit status and Kind, known when the channel ends.", ExecReturnsOutputAndExitStatusAsync),
		new("Exec_SeparatesStandardError", "ISshChannel.ErrorStream carries the standard error of a command, apart from the standard output.", ExecSeparatesStandardErrorAsync),
		new("Exec_StandardInput_ReachesTheCommand_AndCompleteWritingEndsIt", "ISshChannel.CompleteWritingAsync: ends the writing direction and keeps reading; twice is harmless; writing afterwards fails.", ExecStandardInputEndsWithCompleteWritingAsync),
		new("Exec_ReportsTheSignalThatEndedTheCommand", "SshChannelExit.ExitSignal: the name of the signal without the SIG prefix, and no exit status.", ExecReportsTheSignalThatEndedTheCommandAsync),
		new("Exec_ConcurrentOpens_AreIndependent", "ISshChannelProvider: implementations must be safe for concurrent opens, and channels do not mix their output.", ExecConcurrentOpensAreIndependentAsync),
		new("DirectTcpIp_CarriesBytesBothWays", "OpenDirectTcpIpAsync: a TCP connection from the device carries bytes both ways; it has no error stream and no exit status.", DirectTcpIpCarriesBytesBothWaysAsync),
		new("DirectTcpIp_ToARefusedTarget_EndsTheStream", "OpenDirectTcpIpAsync: a target the device cannot reach ends the stream without data (or fails the read as a connection failure) instead of hanging.", DirectTcpIpToARefusedTargetEndsTheStreamAsync),
		new("Open_OfAnUnsupportedKind_FailsUnsupported_BeforeAnyNetworkUse", "A kind the provider cannot open throws DeviceUnsupportedException without touching the network or the budget.", OpenOfAnUnsupportedKindFailsBeforeAnyNetworkUseAsync),
		new("Open_BeyondTheBudget_FailsAtOnce_AndAClosedChannelGivesItsSlotBack", "MaxConcurrentChannels counts the shell; beyond it an open fails at once with DeviceBusyException and never waits; a closed channel frees its slot.", OpenBeyondTheBudgetFailsAtOnceAndAClosedChannelGivesItsSlotBackAsync),
		new("Open_Concurrently_NeverExceedsTheBudget", "Concurrent opens respect the budget exactly: the room beside the shell is filled and every other open is refused with DeviceBusyException.", OpenConcurrentlyNeverExceedsTheBudgetAsync),
		new("Open_WithInvalidArguments_Throws_BeforeTheBudgetIsTouched", "A blank command, an invalid port or host, or invalid SshChannelOptions throw ArgumentException before the network or the budget is used.", OpenWithInvalidArgumentsThrowsBeforeTheBudgetIsTouchedAsync),
		new("Open_WithACancelledToken_ThrowsAndTakesNoSlot", "Every open observes its token: a cancelled token throws OperationCanceledException and leaves the budget whole.", OpenWithACancelledTokenThrowsAndTakesNoSlotAsync),
		new("Read_Cancelled_ReturnsWithinOneSecond", "ISshChannel.Stream: a read that is cancelled throws OperationCanceledException within a bounded time.", ReadCancelledReturnsWithinOneSecondAsync),
		new("Overflow_ClosesTheChannel_AndTheNextReadReportsTheLimit", "SshChannelOptions.MaxBufferedBytes: at the limit the provider closes the channel (its slot comes back) and the next read throws DeviceOutputLimitExceededException; other channels are untouched.", OverflowClosesTheChannelAndTheNextReadReportsTheLimitAsync),
		new("Dispose_OfARunningChannel_IsBounded_AndFreesItsSlot", "ISshChannel.DisposeAsync: bounded, idempotent, and the slot comes back.", DisposeOfARunningChannelIsBoundedAndFreesItsSlotAsync),
		new("Dispose_AfterTheConnectionWasClosed_NeverThrowsOrHangs", "Disposal after the connection was closed (the order the owner of a lease uses) never throws and never hangs.", DisposeAfterTheConnectionWasClosedNeverThrowsOrHangsAsync),
		new("Open_AfterTheConnectionWasClosed_FailsAsAConnectionFailure", "A connection that is gone throws DeviceConnectionException from every open, at once.", OpenAfterTheConnectionWasClosedFailsAsAConnectionFailureAsync),
	];

	/// <summary>Finds a scenario by its name.</summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>The scenario.</returns>
	/// <exception cref="ArgumentException">There is no scenario of that name.</exception>
	public static ContractScenario<ISshChannelProviderContractHarness> Find(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		foreach (ContractScenario<ISshChannelProviderContractHarness> scenario in All)
		{
			if (string.Equals(scenario.Name, name, StringComparison.Ordinal))
			{
				return scenario;
			}
		}

		throw new ArgumentException($"There is no SSH channel provider contract scenario named '{name}'.", nameof(name));
	}
}
