// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the prompt the engine hands a driver when a send is rejected (<see cref="RejectedSend.StartPrompt"/>): the prompt the first line was about to be typed at.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RejectedSendStartPromptTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<DeviceSession> OpenAsync(SeamDriver driver, CandidateDevice device) =>
		await TestSessions.OpenAsync(
			device.Transport,
			TestSessions.Options(driver.Platform.Name, _time, driverRegistry: DeviceDriverRegistry.CreateBuilder().Add(driver.Platform.Name, () => driver).Build()));

	/// <summary>
	/// Verifies that the driver is handed the prompt the first line was about to be typed at, not the prompt of the reply to the rejected line: the prompt of this device changes while the send runs.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenALineIsRejected_HandsTheDriverThePromptTheSendBeganAt()
	{
		// Arrange
		SeamDriver driver = new(CandidateDescriptors.Base());
		CandidateDevice device = new(_time) { ShowsDirtyMarker = true };
		await using DeviceSession session = await OpenAsync(driver, device);

		// Act
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["set a", "bad line"], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal("dev(cfg)#", driver.Seen?.StartPrompt);
		Assert.Contains("set a", device.Candidate);
	}

	/// <summary>
	/// Verifies that a send that does not enter the mode is handed the prompt the session was at when the send began, which is what an earlier send left: the driver cannot learn that from a hook that did not run.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheSendDoesNotEnterTheMode_HandsTheDriverThePromptTheEarlierSendLeft()
	{
		// Arrange
		SeamDriver driver = new(CandidateDescriptors.Base());
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(driver, device);
		_ = await session.SendConfigAsync(["set a"], new ConfigOptions { ExitConfigMode = false }, Ct);
		device.ShowsDirtyMarker = true;

		// Act
		_ = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["set b", "bad line"], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false }, Ct));

		// Assert
		Assert.Equal("dev(cfg)#", driver.Seen?.StartPrompt);
		Assert.Equal(1, driver.Entered);
	}

	/// <summary>
	/// Verifies that a driver that is not told a prompt (a record made without one) reads it as not known: the property is empty rather than absent.
	/// </summary>
	[Fact]
	public void StartPrompt_WhenTheRecordIsMadeWithoutOne_IsEmpty()
	{
		// Arrange
		RejectedSend rejected = new(["a"], 0, DiscardConfirmed: false, DiscardFailed: false, RejectionCleanup.Left);

		// Act
		string prompt = rejected.StartPrompt;

		// Assert
		Assert.Equal(string.Empty, prompt);
	}

	/// <summary>A driver that records the rejected send and how often a send entered the mode.</summary>
	/// <param name="descriptor">The description of the platform.</param>
	private sealed class SeamDriver(PlatformDescriptor descriptor) : DeviceDriver(descriptor)
	{
		public RejectedSend? Seen { get; private set; }

		public int Entered { get; private set; }

		protected internal override ValueTask<string> EnterConfigAsync(DriverContext context, string? command, CancellationToken cancellationToken)
		{
			Entered++;
			return base.EnterConfigAsync(context, command, cancellationToken);
		}

		protected internal override int? RetainedLineCountAfterRejection(RejectedSend rejected)
		{
			Seen = rejected;
			return base.RetainedLineCountAfterRejection(rejected);
		}
	}
}
