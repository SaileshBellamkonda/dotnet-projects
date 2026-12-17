// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Harness;

/// <summary>
/// Proves that the fake worker of the harness models what the real one does with <see cref="DeviceConfigOptions.DiscardCandidateOnError"/> and with the retained line count of a
/// rejected line, so the workflow tests that script or use it stand on a faithful model: a shared candidate that outlives the session, a discard that leaves it clean, a
/// candidate that already holds another administrator's lines and refuses the send, and the platforms that cannot discard.
/// </summary>
/// <remarks>
/// These tests exercise the fake directly, on purpose. The retained count of a rejected line without the option is used by the push workflow tests through the fake, but no
/// workflow passes <see cref="DeviceConfigOptions.DiscardCandidateOnError"/> today (<see cref="ConfigChangeV2"/> does not expose it), so nothing else would notice the discard path of
/// the fake drifting from the worker. They guard it for the workflow tests that script a discard through <see cref="FakeNetTillerSteps"/> once the option reaches a change.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HarnessDiscardModelTests
{
	private const string HOST = "r1";
	private const string PATTERN = "^error";

	private static readonly string[] _lines = ["set a", FakeDevice.REJECT_MARKER + " b", "set c"];

	private static (FakeNetTillerSteps Steps, FakeDevice Device) Start(FakePlatform platform)
	{
		FakeFleet fleet = new();
		FakeDevice device = fleet.Device(HOST);
		device.Platform = platform;
		device.Running.Add("hostname r1");
		return (new FakeNetTillerSteps(fleet, "default"), device);
	}

	private static DeviceConfigRequestV2 Request(DeviceConfigOptions options, string? errorPattern = PATTERN, IReadOnlyList<string>? rollback = null)
		=> new(_lines, new DeviceConnectionOverrideV2(HOST)) { Options = options, ErrorPattern = errorPattern, RollbackCommands = rollback };

	#region A confirmed discard

	/// <summary>
	/// Verifies that a rejected line on a clean shared candidate leaves the candidate clean again (the lines before the rejected one are gone with it), reports that the device holds none of the lines,
	/// and sends no rollback, with the discard option and without it alike: the rollback lines of the request do not turn the automatic discard off.
	/// </summary>
	/// <param name="platform">The platform.</param>
	[Theory]
	[InlineData(nameof(FakePlatform.Junos))]
	[InlineData(nameof(FakePlatform.PanOs))]
	public async Task SendConfigV2Async_RejectedLineWithDiscard_LeavesTheCandidateCleanAndReportsNothingHeld(string platform)
	{
		// Arrange
		(FakeNetTillerSteps steps, FakeDevice device) = Start(Enum.Parse<FakePlatform>(platform));

		// Act
		DeviceConfigResultV2 discarded = await steps.SendConfigV2Async(Request(DeviceConfigOptions.CommitAfter | DeviceConfigOptions.DiscardCandidateOnError, rollback: ["delete a"]), TestContext.Current.CancellationToken);
		bool cleanAfterDiscard = device.CandidateIsClean;
		DeviceConfigResultV2 kept = await steps.SendConfigV2Async(Request(DeviceConfigOptions.CommitAfter, rollback: ["delete a"]), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(discarded.ErrorDetected);
		Assert.Equal(0, discarded.RetainedLineCount);
		Assert.Equal(2, discarded.LinesSent);
		Assert.False(discarded.RollbackAttempted);
		Assert.True(cleanAfterDiscard);
		Assert.Equal(0, kept.RetainedLineCount);
		Assert.False(kept.RollbackAttempted);
		Assert.False(kept.RolledBack);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, kept.Rollback);
		Assert.True(device.CandidateIsClean);
		Assert.Equal(["hostname r1"], device.Running);
	}

	/// <summary>
	/// Verifies that on a shared candidate that already holds another administrator's lines a rejected line is not discarded (the candidate was not clean), and that the rollback lines of the request are not sent
	/// or committed either: the lines stay pending, the count says how many, and the outcome is unknown.
	/// </summary>
	/// <param name="platform">The platform.</param>
	[Theory]
	[InlineData(nameof(FakePlatform.Junos))]
	[InlineData(nameof(FakePlatform.PanOs))]
	public async Task SendConfigV2Async_RejectedLineOnACandidateThatWasNotClean_LeavesTheLinesPendingAndSendsNoRollbackLine(string platform)
	{
		// Arrange
		(FakeNetTillerSteps steps, FakeDevice device) = Start(Enum.Parse<FakePlatform>(platform));
		device.BeginSession();
		_ = device.ApplyToCandidate(["set someone-elses-line"]);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(Request(DeviceConfigOptions.CommitAfter, rollback: ["delete a"]), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.Equal(1, result.RetainedLineCount);
		Assert.False(result.RollbackAttempted);
		Assert.False(result.RolledBack);
		Assert.Equal(NetTillerRollbackOutcome.Unknown, result.Rollback);
		Assert.Equal(["hostname r1", "set someone-elses-line", "set a"], device.CandidateLines);
		Assert.Equal(["hostname r1"], device.Running);
	}

	/// <summary>
	/// Verifies that a committing push without rollback lines discards a rejected send on a shared candidate by itself, without the option.
	/// </summary>
	/// <param name="platform">The platform.</param>
	[Theory]
	[InlineData(nameof(FakePlatform.Junos))]
	[InlineData(nameof(FakePlatform.PanOs))]
	public async Task SendConfigV2Async_RejectedLineWithoutRollbackLines_DiscardsAutomatically(string platform)
	{
		// Arrange
		(FakeNetTillerSteps steps, FakeDevice device) = Start(Enum.Parse<FakePlatform>(platform));

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(Request(DeviceConfigOptions.CommitAfter), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(0, result.RetainedLineCount);
		Assert.True(device.CandidateIsClean);
		Assert.Equal(["hostname r1"], device.Running);
	}

	#endregion

	#region A candidate that is not clean, and platforms that cannot discard

	/// <summary>
	/// Verifies that a candidate that already holds uncommitted changes refuses the send with <c>[NT:Unsupported]</c> before the first line is written, and that nothing is
	/// discarded (the other administrator's lines are still pending).
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_DiscardOnADirtyCandidate_IsRefusedAndNothingIsDiscarded()
	{
		// Arrange
		(FakeNetTillerSteps steps, FakeDevice device) = Start(FakePlatform.Junos);
		device.BeginSession();
		_ = device.ApplyToCandidate(["set someone-elses-line"]);

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => steps.SendConfigV2Async(Request(DeviceConfigOptions.CommitAfter | DeviceConfigOptions.DiscardCandidateOnError), TestContext.Current.CancellationToken));

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.Equal(["hostname r1", "set someone-elses-line"], device.CandidateLines);
	}

	/// <summary>
	/// Verifies that the option is refused (<c>[NT:Unsupported]</c>) on the platforms that cannot discard a candidate (a classic device has none, the others discard a private one when the
	/// session ends), without a commit, when configuration mode is left on purpose, and without an error pattern.
	/// </summary>
	/// <param name="platform">The platform.</param>
	/// <param name="options">The flags.</param>
	/// <param name="errorPattern">The error pattern.</param>
	[Theory]
	[InlineData(nameof(FakePlatform.Classic), DeviceConfigOptions.CommitAfter | DeviceConfigOptions.DiscardCandidateOnError, PATTERN)]
	[InlineData(nameof(FakePlatform.CiscoXr), DeviceConfigOptions.CommitAfter | DeviceConfigOptions.DiscardCandidateOnError, PATTERN)]
	[InlineData(nameof(FakePlatform.VyOs), DeviceConfigOptions.CommitAfter | DeviceConfigOptions.DiscardCandidateOnError, PATTERN)]
	[InlineData(nameof(FakePlatform.HuaweiVrpV8), DeviceConfigOptions.CommitAfter | DeviceConfigOptions.DiscardCandidateOnError, PATTERN)]
	[InlineData(nameof(FakePlatform.Junos), DeviceConfigOptions.DiscardCandidateOnError, PATTERN)]
	[InlineData(nameof(FakePlatform.Junos), DeviceConfigOptions.CommitAfter | DeviceConfigOptions.DiscardCandidateOnError | DeviceConfigOptions.StayInConfigMode, PATTERN)]
	[InlineData(nameof(FakePlatform.Junos), DeviceConfigOptions.CommitAfter | DeviceConfigOptions.DiscardCandidateOnError, null)]
	public async Task SendConfigV2Async_DiscardThatCannotBeHonoured_IsRefusedBeforeTheDeviceIsTouched(string platform, DeviceConfigOptions options, string? errorPattern)
	{
		// Arrange
		(FakeNetTillerSteps steps, FakeDevice device) = Start(Enum.Parse<FakePlatform>(platform));

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => steps.SendConfigV2Async(Request(options, errorPattern), TestContext.Current.CancellationToken));

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
		Assert.True(device.CandidateIsClean);
		Assert.Equal(["hostname r1"], device.Running);
	}

	#endregion

	#region The retained line count of a rejection without a discard

	/// <summary>
	/// Verifies what the fake reports as retained after a rejected line without the option, as the worker does: the lines before the rejected one on a platform that applies them as
	/// they are entered, and none on a shared candidate, which the automatic rollback discards, or on the platforms whose private candidate is discarded when configuration mode
	/// is left.
	/// </summary>
	/// <param name="platform">The platform.</param>
	/// <param name="expected">The expected count.</param>
	[Theory]
	[InlineData(nameof(FakePlatform.Classic), 1)]
	[InlineData(nameof(FakePlatform.Junos), 0)]
	[InlineData(nameof(FakePlatform.CiscoXr), 0)]
	[InlineData(nameof(FakePlatform.VyOs), 0)]
	public async Task SendConfigV2Async_RejectedLineWithoutDiscard_ReportsWhatThePlatformHolds(string platform, int expected)
	{
		// Arrange
		FakePlatform kind = Enum.Parse<FakePlatform>(platform);
		(FakeNetTillerSteps steps, _) = Start(kind);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(Request(kind == FakePlatform.Classic ? DeviceConfigOptions.None : DeviceConfigOptions.CommitAfter), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.Equal(2, result.LinesSent);
		Assert.Equal(expected, result.RetainedLineCount);
	}

	#endregion
}
