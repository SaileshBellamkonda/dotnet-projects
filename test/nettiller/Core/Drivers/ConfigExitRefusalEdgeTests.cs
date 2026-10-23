// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of what the engine does when the device refuses to leave the configuration mode: it answers the refusal with the command the platform names, and when the platform names none it fails
/// with a mode failure instead of guessing.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigExitRefusalEdgeTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static PlatformDescriptor WithRefusal(string refusalCommand) =>
		CandidateDescriptors.Base() with
		{
			Commit = CandidateDescriptors.Base().Commit with { Lifetime = CandidateLifetime.Persistent, Reject = RejectModel.KeepsAccepted, DiscardOnExit = false },
			Config = new ConfigSpec { EnterCommand = "configure", ExitCommand = "exit", ExitRefusalPattern = "Uncommitted changes", ExitRefusalCommand = refusalCommand },
		};

	/// <summary>
	/// Verifies that a refusal pattern with an empty refusal command is a valid description (an empty command counts as none), and that a refusal then ends the exit with a mode failure in the fixed
	/// sentence, because there is nothing to answer it with.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheExitIsRefusedAndNoRefusalCommandIsKnown_ThrowsAModeFailure()
	{
		// Arrange
		PlatformDescriptor descriptor = WithRefusal(string.Empty);
		Assert.Empty(descriptor.Validate());
		CandidateDevice device = new(_time) { RefusesExitWhenDirty = true };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);

		// Act
		DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(() => session.SendConfigAsync(["set a"], new ConfigOptions(), Ct));

		// Assert
		Assert.Equal("The device refused to leave configuration mode and no command to answer the refusal is known.", failure.Message);
		Assert.Equal(DeviceModeKind.Config, failure.Kind);
		Assert.True(device.InConfig);
		Assert.DoesNotContain("exit discard\n", device.Transport.Writes);
	}

	/// <summary>
	/// Verifies the contrast: with a refusal command the same refusal is answered with it, the device leaves the mode, and no failure is reported.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheExitIsRefusedAndARefusalCommandIsKnown_AnswersItAndLeavesTheMode()
	{
		// Arrange
		CandidateDevice device = new(_time) { RefusesExitWhenDirty = true };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(WithRefusal("exit discard"), device, _time);

		// Act
		_ = await session.SendConfigAsync(["set a"], new ConfigOptions(), Ct);

		// Assert
		Assert.False(device.InConfig);
		Assert.Empty(device.Candidate);
		Assert.Contains("exit discard\n", device.Transport.Writes);
	}
}
