// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Exceptions;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Tests of the entry that <see cref="FleetExecutor"/> builds for a device whose child orchestration faulted: the code it carries and whether the device is left in an uncertain state.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FleetExecutorTests
{
	/// <summary>
	/// Verifies which child failures leave the device uncertain: an unconfirmed commit and a failure that says the device may hold part of the change are, any other code is not.
	/// </summary>
	/// <param name="reason">The reason of the child failure.</param>
	/// <param name="code">The code the entry carries.</param>
	/// <param name="uncertain">Whether the entry is uncertain.</param>
	[Theory]
	[InlineData("[NT:CommitOutcomeUnknown] The device did not confirm the commit.", DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, true)]
	[InlineData("[NT:ConfigRejected] [NT:Rollback=Unknown] [NT:Partial=Yes] The device rejected a line.", DeviceErrorCodes.CONFIG_REJECTED, true)]
	[InlineData("[NT:Timeout] The device did not answer.", DeviceErrorCodes.TIMEOUT, false)]
	[InlineData("The child failed without a code.", DeviceErrorCodes.UNKNOWN, false)]
	public void FailedEntry_ChildFailure_SaysWhetherTheDeviceIsUncertain(string reason, string code, bool uncertain)
	{
		// Arrange
		SubOrchestrationFailedException exception = new(1, 2, "NetTiller/Config/Push", "V2", reason, null!);

		// Act
		FleetDeviceEntryV2 entry = FleetExecutor.FailedEntry("r1", nameof(ConfigPushOutcome.Failed), exception);

		// Assert
		Assert.True(entry.Failed);
		Assert.Equal(code, entry.ErrorCode);
		Assert.Equal(uncertain, entry.Uncertain);
	}
}
