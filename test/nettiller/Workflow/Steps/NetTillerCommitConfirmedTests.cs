// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Unit tests of how the configuration steps report a commit that completed and was followed by a failing step (Core raises it as a
/// <see cref="DeviceCommitOutcomeUnknownException"/> with <see cref="DeviceCommitOutcomeUnknownException.CommitConfirmed"/>): the same code as
/// an unknown outcome, so a workflow reconciles both by reading the device back, a reason that says the commit completed, no rollback, and
/// no device output.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerCommitConfirmedTests
{
	private const string CONFIRMED_PHRASE = "The commit completed but a later step failed";

	private const string DEVICE_TEXT = "RP/0/RP0/CPU0:router-secret-prompt";

	private static readonly string[] _lines = ["interface Gi0/1", "description uplink"];

	private static DeviceCommitOutcomeUnknownException Confirmed() =>
		new("Core wording that the step must not depend on.", new DeviceReadTimeoutException($"Timed out waiting for the pattern '{DEVICE_TEXT}'"))
		{
			CommitConfirmed = true,
			PartialOutput = DEVICE_TEXT,
		};

	private static async Task<StepFailureException> ThrowsFailureAsync(Func<Task> action)
		=> await Assert.ThrowsAsync<StepFailureException>(action).ConfigureAwait(true);

	private static NetTillerConfigSteps Configs(FakeNetTillerClient client, string deviceType)
		=> TestHarness.Configs(client, TestHarness.StepOptions(), TestHarness.CoreOptions(o => o.DeviceType = deviceType));

	#region Config/Send

	/// <summary>
	/// Verifies that a push whose commit completed and whose next step failed fails with the unknown-outcome code and a reason that says the
	/// commit completed, that it is not retriable and is not rolled back, and that the device text of the failed step stays out of the reason.
	/// </summary>
	/// <param name="deviceType">The commit-model device type.</param>
	[Theory]
	[InlineData("cisco_xr")]
	[InlineData("juniper_junos")]
	[InlineData("vyos")]
	[InlineData("nokia_srl")]
	public async Task SendConfigV2Async_WhenTheCommitCompletedButALaterStepFailed_FailsNonRetriableWithoutRollback(string deviceType)
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => throw Confirmed() };
		NetTillerConfigSteps steps = Configs(client, deviceType);
		DeviceConfigRequestV2 request = new(_lines) { Options = DeviceConfigOptions.CommitAfter, RollbackCommands = ["no description"] };

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(request, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:CommitOutcomeUnknown] [NT:Rollback=Unknown] " + CONFIRMED_PHRASE, failure.Message, StringComparison.Ordinal);
		Assert.Contains("read the device configuration back", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(DEVICE_TEXT, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("Core wording", failure.Message, StringComparison.Ordinal);
		Assert.Equal(typeof(DeviceCommitOutcomeUnknownException).FullName, failure.FailureDetails?.ErrorType);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that the two unknown outcomes share the code and differ in the text: the unconfirmed one keeps saying that the commit may or may
	/// not have been applied and does not claim it completed.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_TellsAConfirmedCommitFromAnUnconfirmedOneOnlyByTheMessage()
	{
		// Arrange
		FakeNetTillerClient unconfirmedClient = new() { OnSendConfig = (_, _, _) => throw new DeviceCommitOutcomeUnknownException("The commit was sent, but the device did not report its outcome.") };
		FakeNetTillerClient confirmedClient = new() { OnSendConfig = (_, _, _) => throw Confirmed() };
		DeviceConfigRequestV2 request = new(_lines) { Options = DeviceConfigOptions.CommitAfter };

		// Act
		StepFailureException unconfirmed = await ThrowsFailureAsync(() => Configs(unconfirmedClient, "cisco_xr").SendConfigV2Async(request, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException confirmed = await ThrowsFailureAsync(() => Configs(confirmedClient, "cisco_xr").SendConfigV2Async(request, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:CommitOutcomeUnknown] ", unconfirmed.Message, StringComparison.Ordinal);
		Assert.StartsWith("[NT:CommitOutcomeUnknown] ", confirmed.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("completed but a later step failed", unconfirmed.Message, StringComparison.Ordinal);
		Assert.Contains("completed but a later step failed", confirmed.Message, StringComparison.Ordinal);
		Assert.NotEqual(unconfirmed.Message, confirmed.Message);
	}

	#endregion

	#region Config/Commit

	/// <summary>
	/// Verifies that the standalone commit reports a commit that completed before a failing step the same way.
	/// </summary>
	[Fact]
	public async Task CommitConfigV2Async_WhenTheCommitCompletedButALaterStepFailed_FailsNonRetriableWithTheConfirmedReason()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => throw Confirmed() };
		NetTillerConfigSteps steps = Configs(client, "juniper_junos");

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.CommitConfigV2Async(new DeviceConfigCommitRequestV2(), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:CommitOutcomeUnknown] [NT:Rollback=Unknown] " + CONFIRMED_PHRASE, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(DEVICE_TEXT, failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
	}

	#endregion

	#region Mapper

	/// <summary>
	/// Verifies that the mapper gives the confirmed commit the code of every unknown commit outcome (no new code), as a non-retriable failure
	/// that is not a transport failure, and a fixed message that does not depend on the wording or the inner failure of the Core exception.
	/// </summary>
	[Fact]
	public void CodeForAndMessageFor_ForAConfirmedCommit_UseTheSameCodeAndAFixedMessage()
	{
		// Arrange
		DeviceCommitOutcomeUnknownException confirmed = Confirmed();
		DeviceCommitOutcomeUnknownException unconfirmed = new("The commit was sent, but the device did not report its outcome.");

		// Act
		string code = NetTillerFailureMapper.CodeFor(confirmed);
		string message = NetTillerFailureMapper.MessageFor(confirmed);

		// Assert
		Assert.Equal(NetTillerFailureMapper.CodeFor(unconfirmed), code);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, code);
		Assert.True(NetTillerFailure.IsNonRetriableCode(code));
		Assert.False(NetTillerFailureMapper.IsTransportFailure(code));
		Assert.Equal(NetTillerFailureMapper.COMMIT_CONFIRMED_MESSAGE, message);
		Assert.StartsWith(CONFIRMED_PHRASE, message, StringComparison.Ordinal);
		Assert.Equal("The commit was sent, but the device did not report its outcome.", NetTillerFailureMapper.MessageFor(unconfirmed));
	}

	#endregion
}
