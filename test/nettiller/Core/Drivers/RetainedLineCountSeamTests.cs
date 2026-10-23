// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the seam a family with block-wise lines overrides to count the lines the device still holds after a rejected line: the session asks the driver, and tells it what the cleanup did.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RetainedLineCountSeamTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static PlatformDescriptor SharedCandidate() =>
		CandidateDescriptors.Base() with
		{
			Commit = CandidateDescriptors.Base().Commit with
			{
				Lifetime = CandidateLifetime.Shared,
				Reject = RejectModel.KeepsAccepted,
				DiscardOnExit = false,
				DiscardCommand = "discard",
				CandidateDiffCommand = "diff",
			},
		};

	private async Task<DeviceSession> OpenAsync(SeamDriver driver, CandidateDevice device) =>
		await TestSessions.OpenAsync(
			device.Transport,
			TestSessions.Options(driver.Platform.Name, _time, driverRegistry: DeviceDriverRegistry.CreateBuilder().Add(driver.Platform.Name, () => driver).Build()));

	/// <summary>
	/// Verifies that the count of a rejected line is the answer of the driver, which is handed the lines of the send, the rejected index, and what the cleanup achieved.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenALineIsRejected_ReportsWhatTheDriverCountsFromTheCleanup()
	{
		// Arrange
		SeamDriver driver = new(SharedCandidate()) { Answer = 42 };
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(driver, device);
		ConfigOptions options = new() { CommitAfter = true, DiscardCandidateOnError = true, ErrorPattern = "^% Error" };

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["set a", "bad line", "set never"], options, Ct));

		// Assert
		Assert.Equal(42, failure.RetainedLineCount);
		RejectedSend seen = Assert.IsType<RejectedSend>(driver.Seen);
		Assert.Equal(["set a", "bad line", "set never"], seen.Commands);
		Assert.Equal(1, seen.Index);
		Assert.True(seen.DiscardConfirmed);
		Assert.False(seen.DiscardFailed);
		Assert.Equal(RejectionCleanup.Left, seen.Cleanup);
	}

	/// <summary>
	/// Verifies that a driver that cannot tell what the device holds reports the count as unknown, not as a number.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheDriverCannotCountTheLines_ReportsTheCountAsUnknown()
	{
		// Arrange
		SeamDriver driver = new(SharedCandidate()) { Answer = null };
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(driver, device);
		ConfigOptions options = new() { ErrorPattern = "^% Error" };

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["set a", "bad line"], options, Ct));

		// Assert
		Assert.Null(failure.RetainedLineCount);
		Assert.NotNull(driver.Seen);
		Assert.False(driver.Seen.DiscardConfirmed);
	}

	private sealed class SeamDriver(PlatformDescriptor descriptor) : DeviceDriver(descriptor)
	{
		public int? Answer { get; init; }

		public RejectedSend? Seen { get; private set; }

		protected internal override int? RetainedLineCountAfterRejection(RejectedSend rejected)
		{
			Seen = rejected;
			return Answer;
		}
	}
}
