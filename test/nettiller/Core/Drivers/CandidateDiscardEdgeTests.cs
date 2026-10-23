// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the ways a platform can tell whether its candidate configuration holds lines (a difference command, a marker in the prompt, or neither) and of the save that runs in the candidate mode,
/// on a scripted device and a description of the test's own making.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CandidateDiscardEdgeTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static PlatformDescriptor PersistentWithDiff() =>
		CandidateDescriptors.Base() with
		{
			Commit = CandidateDescriptors.Base().Commit with
			{
				Lifetime = CandidateLifetime.Persistent,
				Reject = RejectModel.DiscardsAll,
				DiscardOnEntry = true,
				DiscardOnExit = true,
				DiscardCommand = "discard",
				CandidateDiffCommand = "diff",
			},
		};

	private static PlatformDescriptor SharedWithDiff() =>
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

	private static string[] Written(CandidateDevice device, int after) => [.. device.Transport.Writes.Skip(after).Where(static write => write != "\n")];

	/// <summary>
	/// Verifies that a platform whose prompt shows no marker asks for the difference before it discards what an earlier session left, and discards when the difference holds lines.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnAPersistentCandidateWithoutAMarker_AsksForTheDifferenceBeforeDiscardingOnEntry()
	{
		// Arrange
		CandidateDevice device = new(_time);
		device.Candidate.Add("left-by-an-earlier-session");
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(PersistentWithDiff(), device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		_ = await session.SendConfigAsync(["set a"], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.Equal(["configure\n", "diff\n", "discard\n", "diff\n", "set a\n", "commit\n"], Written(device, before).Take(6));
		Assert.Equal(1, device.Discards);
		Assert.Equal(["set a"], device.Running);
		Assert.Empty(device.Candidate);
	}

	/// <summary>
	/// Verifies that the same platform discards nothing when the difference is empty.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnAPersistentCandidateWithoutAMarkerThatIsClean_DiscardsNothing()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(PersistentWithDiff(), device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		_ = await session.SendConfigAsync(["set a"], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.Equal(["configure\n", "diff\n", "set a\n", "commit\n"], Written(device, before).Take(4));
		Assert.Equal(0, device.Discards);
	}

	/// <summary>
	/// Verifies that the discard on request is confirmed only when the difference is empty afterwards: a device that discards confirms it, a device that ignores the command does not.
	/// </summary>
	/// <param name="ignoresDiscard">Whether the device ignores the discard command.</param>
	/// <param name="expected">Whether the discard is confirmed.</param>
	[Theory]
	[InlineData(false, true)]
	[InlineData(true, false)]
	public async Task DiscardAsync_OnASharedCandidateWithADiffCommand_ConfirmsOnlyWhenTheDifferenceIsEmptyAfterwards(bool ignoresDiscard, bool expected)
	{
		// Arrange
		CandidateDevice device = new(_time) { IgnoresDiscard = ignoresDiscard };
		device.Candidate.Add("set a");
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(SharedWithDiff(), device, _time);

		// Act
		bool confirmed = await session.RunDriverAsync(session.Driver.DiscardAsync, Ct);

		// Assert
		Assert.Equal(expected, confirmed);
		Assert.Equal(1, device.Discards);
	}

	/// <summary>
	/// Verifies that a platform that has a discard command and no way to read its candidate sends the command and never reports it as confirmed.
	/// </summary>
	[Fact]
	public async Task DiscardAsync_OnAPlatformThatCannotReadItsCandidate_SendsTheCommandAndDoesNotConfirm()
	{
		// Arrange
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with { Commit = CandidateDescriptors.Base().Commit with { DiscardCommand = "discard" } };
		CandidateDevice device = new(_time);
		device.Candidate.Add("set a");
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);

		// Act
		bool confirmed = await session.RunDriverAsync(session.Driver.DiscardAsync, Ct);

		// Assert
		Assert.False(confirmed);
		Assert.Equal(1, device.Discards);
		Assert.Empty(device.Candidate);
	}

	/// <summary>
	/// Verifies that the flow refuses to discard on a platform without a discard command, in the fixed sentence, and sends nothing.
	/// </summary>
	[Fact]
	public async Task DiscardCandidateAsync_OnAPlatformWithoutADiscardCommand_ThrowsUnsupportedWithoutSending()
	{
		// Arrange
		FakeDriverContext context = new(CandidateDescriptors.Base());

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => DescriptorFlows.DiscardCandidateAsync(context, Ct).AsTask());

		// Assert
		Assert.Equal("Device type 'candidate_test' cannot discard its candidate configuration.", failure.Message);
		Assert.Empty(context.Actions);
	}

	/// <summary>
	/// Verifies that a save that runs in the candidate mode enters the configuration mode the platform names for it and writes the command there.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_RunningInTheCandidateMode_EntersTheModeThenSaves()
	{
		// Arrange
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with
		{
			Prompt = new PromptSpec { Terminators = ["#", ">"], Modes = [new ModeRule { Mode = PlatformMode.Candidate, Pattern = @"\(cfg\)\*?#[ \t]*\z" }] },
			Config = new ConfigSpec { TargetMode = PlatformMode.Candidate, EnterCommand = "configure", ExitCommand = "exit" },
			Save = new SaveSpec { Command = "save", RunsIn = PlatformMode.Candidate, EmptyReplyIsSuccess = true },
		};
		Assert.Empty(descriptor.Validate());
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		_ = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(["configure\n", "save\n"], Written(device, before));
		Assert.Equal(["save"], device.Saves);
	}

	/// <summary>
	/// Verifies that a save that names no configuration mode to run in (no mode at all, or the user mode) is written where the session is, without entering another mode first.
	/// </summary>
	/// <param name="runsIn">The mode the save runs in, or <see langword="null"/>.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(PlatformMode.User)]
	public async Task SaveConfigAsync_WithoutAConfigurationModeToRunIn_WritesTheCommandWhereTheSessionIs(PlatformMode? runsIn)
	{
		// Arrange
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with { Save = new SaveSpec { Command = "save", RunsIn = runsIn, EmptyReplyIsSuccess = true } };
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		_ = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(["save\n"], Written(device, before));
		Assert.False(device.InConfig);
	}
}
