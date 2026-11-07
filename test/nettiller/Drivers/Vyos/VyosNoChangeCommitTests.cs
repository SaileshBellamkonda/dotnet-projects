// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Vyos;

/// <summary>
/// Tests of the commit that changes nothing on VyOS: the device says <c>No configuration changes to commit</c> and returns the prompt, which is a commit like any other and not a failure, so that
/// a send can be repeated.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class VyosNoChangeCommitTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a commit with nothing staged returns the text of the device and does not fail.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenNothingIsStaged_ReturnsTheReplyOfTheDevice()
	{
		// Arrange
		VyosScript device = new();
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", device.Attach(_time), _time);
		_ = await session.EnterConfigModeAsync(cancellationToken: Ct);

		// Act
		string output = await session.CommitAsync(cancellationToken: Ct);

		// Assert
		Assert.Contains("No configuration changes to commit", output, StringComparison.Ordinal);
		Assert.Single(device.Commits);
	}

	/// <summary>
	/// Verifies that sending the same lines twice commits both times: the second send stages nothing, and the device's answer to its commit is a success.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheSameLinesAreSentTwice_CommitsBothTimes()
	{
		// Arrange
		VyosScript device = new();
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", device.Attach(_time), _time);
		ConfigOptions options = new() { CommitAfter = true };

		// Act
		ConfigResult first = await session.SendConfigAsync(["set system time-zone UTC"], options, Ct);
		ConfigResult second = await session.SendConfigAsync(["set system time-zone UTC"], options, Ct);

		// Assert
		Assert.True(first.Committed);
		Assert.True(second.Committed);
		Assert.False(second.ErrorDetected);
		Assert.Contains("already exists", second.Output, StringComparison.Ordinal);
		Assert.Equal(2, device.Commits.Count);
		Assert.Equal(["set system time-zone UTC"], device.Running);
		Assert.Empty(device.Candidate);
	}

	/// <summary>
	/// Verifies that the reply to a set of a value the device already holds is a note and not a rejected configuration line, although it starts like one.
	/// </summary>
	[Fact]
	public void DefaultErrorPattern_WhenTheReplyIsTheCaptureOfASetOfAnExistingValue_DoesNotMatch()
	{
		// Arrange
		Regex pattern = new(new VyosDriver().DefaultErrorPattern, RegexOptions.Multiline, TimeSpan.FromSeconds(1));

		// Act
		bool matches = pattern.IsMatch(VyosTranscripts.SET_ALREADY_EXISTS);

		// Assert
		Assert.False(matches);
	}

	/// <summary>
	/// Verifies that the reply to a commit with nothing staged is not taken for a rejected configuration line.
	/// </summary>
	[Fact]
	public void DefaultErrorPattern_WhenTheReplyIsTheCaptureOfACommitWithNothingStaged_DoesNotMatch()
	{
		// Arrange
		Regex pattern = new(new VyosDriver().DefaultErrorPattern, RegexOptions.Multiline, TimeSpan.FromSeconds(1));

		// Act
		bool matches = pattern.IsMatch(VyosTranscripts.COMMIT_NO_CHANGES);

		// Assert
		Assert.False(matches);
	}
}
