// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Consumer;

/// <summary>
/// Consumer-style tests of replaying a recorded session: what a project that references the test-support package writes to run its code again over a recording of the device, with no device and no wall time, and to see what a changed session does to the replay.
/// </summary>
/// <remarks>
/// A test records the session on the in-memory device in one host, and replays the recording in a second host whose protocol is the replay protocol; both hosts are built from the public surface of the packages. Every expected text is a literal. The time that a replay takes on the manual clock is compared with the time that the recorded run took on its own manual clock: the replayed session waits as the recorded one did, which is the client's own waiting.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReplayConsumerTests : IDisposable
{
	private const string COMMITTED_OUTPUT = "configure\nlab1.example.test(cfg)#set a\nlab1.example.test(cfg)#set b\nlab1.example.test(cfg)#commit\ncommit complete\nlab1.example.test(cfg)#exit\nlab1.example.test>";

	private const string REVERSED_OUTPUT = "configure\nlab1.example.test(cfg)#set b\nlab1.example.test(cfg)#set a\nlab1.example.test(cfg)#commit\ncommit complete\nlab1.example.test(cfg)#exit\nlab1.example.test>";

	private const string FEWER_OUTPUT = "configure\nlab1.example.test(cfg)#set a\nlab1.example.test(cfg)#commit\ncommit complete\nlab1.example.test(cfg)#exit\nlab1.example.test>";

	private readonly string _directory = Path.Combine(Path.GetTempPath(), "nettiller-consumer-replay-" + Guid.NewGuid().ToString("N"));

	/// <inheritdoc/>
	public void Dispose()
	{
		if (Directory.Exists(_directory))
		{
			Directory.Delete(_directory, recursive: true);
		}
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	// Records the session on the in-memory device and returns its result, its recording and the time that it took on the manual clock of the recording host.
	private async Task<(ConfigResult Result, SessionRecording Recording, TimeSpan Took)> RecordAsync()
	{
		ManualTimeProvider clock = new();
		(ConfigResult result, string[] files) = await LabHost.RecordAsync(_directory, clock, Ct);
		return (result, await TranscriptReader.ReadFilesAsync(files, Ct), clock.Elapsed);
	}

	// The recording of a session whose first line was written with more spaces than the replayed session writes: what a recording that was edited by hand, or recorded by an older client, looks like.
	private static SessionRecording WithExtraSpacesInTheFirstLine(SessionRecording recording) =>
		recording with { Entries = [.. recording.Entries.Select(static entry => entry.Direction == TranscriptDirection.Write ? entry with { Text = entry.Text!.Replace("set a", "set   a", StringComparison.Ordinal) } : entry)] };

	// The recording of a device that took longer to answer the commit: the first read after the commit line, and every entry after it, is later by the delay.
	private static SessionRecording WithASlowCommitAnswer(SessionRecording recording, TimeSpan delay)
	{
		TranscriptEntry[] entries = [.. recording.Entries];
		int commit = Array.FindIndex(entries, static entry => entry.Direction == TranscriptDirection.Write && entry.Text == "commit\n");
		for (int index = commit + 1; index < entries.Length; index++)
		{
			entries[index] = entries[index] with { Offset = entries[index].Offset + delay };
		}

		return recording with { Entries = entries };
	}

	/// <summary>
	/// Verifies that a session replayed over its own recording, in each mode, gives the answers of the recorded run and commits, and that the manual clock of the replay host ends where the manual clock of the recorded run ended: the replayed session waits as the recorded one
	/// did, on the manual clock and not on the wall clock. (That time is the waiting of the client, so only the test of the slow answer pins the offsets of the recording itself.)
	/// </summary>
	/// <param name="mode">The mode of the replay.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(ReplayMode.Strict)]
	[InlineData(ReplayMode.Tolerant)]
	[InlineData(ReplayMode.Fuzzy)]
	public async Task Replay_OfARecordedSession_GivesTheAnswersOfTheRecordedRun(ReplayMode mode)
	{
		// Arrange
		(ConfigResult recorded, SessionRecording recording, TimeSpan took) = await RecordAsync();
		ManualTimeProvider clock = new();

		// Act
		ConfigResult replayed = await LabHost.ReplayAsync(recording, mode, clock, LabHost.SessionLines(), Ct);

		// Assert
		Assert.Equal(COMMITTED_OUTPUT, recorded.Output);
		Assert.Equal(recorded.Output, replayed.Output);
		Assert.True(replayed.Committed);
		Assert.Equal(took, clock.Elapsed);
	}

	/// <summary>
	/// Verifies that a recording whose first line differs from what the session writes only in the number of spaces is a mismatch in strict mode, and that the exception that the session fails with shows the recorded line and the written line and names the mode.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Replay_OfARecordingWithOtherSpacingInStrictMode_FailsWithAMismatchThatShowsBothLines()
	{
		// Arrange
		(_, SessionRecording recording, _) = await RecordAsync();

		// Act
		ReplayMismatchException mismatch = await Assert.ThrowsAsync<ReplayMismatchException>(() =>
			LabHost.ReplayAsync(WithExtraSpacesInTheFirstLine(recording), ReplayMode.Strict, new ManualTimeProvider(), LabHost.SessionLines(), Ct));

		// Assert
		Assert.Contains("(strict mode)", mismatch.Message, StringComparison.Ordinal);
		Assert.Contains("- expected: set   a", mismatch.Message, StringComparison.Ordinal);
		Assert.Contains("+ actual:   set a", mismatch.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the same recording is replayed in tolerant mode, which ignores the number of spaces, and gives the answers of the recorded run.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Replay_OfARecordingWithOtherSpacingInTolerantMode_GivesTheAnswersOfTheRecordedRun()
	{
		// Arrange
		(ConfigResult recorded, SessionRecording recording, _) = await RecordAsync();

		// Act
		ConfigResult replayed = await LabHost.ReplayAsync(WithExtraSpacesInTheFirstLine(recording), ReplayMode.Tolerant, new ManualTimeProvider(), LabHost.SessionLines(), Ct);

		// Assert
		Assert.Equal(recorded.Output, replayed.Output);
		Assert.True(replayed.Committed);
	}

	/// <summary>
	/// Verifies that a session that writes another line than the recording holds fails with a mismatch in the strict and in the tolerant mode, which is what tells a test that the code under test changed what it says to the device.
	/// </summary>
	/// <param name="mode">The mode of the replay.</param>
	/// <param name="named">The name of the mode as the message of the mismatch gives it.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(ReplayMode.Strict, "(strict mode)")]
	[InlineData(ReplayMode.Tolerant, "(tolerant mode)")]
	public async Task Replay_OfASessionThatWritesAnotherLine_FailsWithAMismatchThatShowsBothLines(ReplayMode mode, string named)
	{
		// Arrange
		(_, SessionRecording recording, _) = await RecordAsync();

		// Act
		ReplayMismatchException mismatch = await Assert.ThrowsAsync<ReplayMismatchException>(() =>
			LabHost.ReplayAsync(recording, mode, new ManualTimeProvider(), ["set x", "set b"], Ct));

		// Assert
		Assert.Contains(named, mismatch.Message, StringComparison.Ordinal);
		Assert.Contains("- expected: set a", mismatch.Message, StringComparison.Ordinal);
		Assert.Contains("+ actual:   set x", mismatch.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the answer of a device that was slow is replayed on the manual clock and not on the wall clock: the session gets the answers of the recorded run, and the clock of the replay host ends three seconds after the clock of the recorded run: the time that the recorded
	/// run took and the three seconds that the recording was given.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Replay_OfADeviceThatAnsweredTheCommitSlowly_MovesTheManualClockByTheDelayOfTheRecording()
	{
		// Arrange
		(ConfigResult recorded, SessionRecording recording, TimeSpan took) = await RecordAsync();
		ManualTimeProvider clock = new();

		// Act
		ConfigResult replayed = await LabHost.ReplayAsync(WithASlowCommitAnswer(recording, TimeSpan.FromSeconds(3)), ReplayMode.Strict, clock, LabHost.SessionLines(), Ct);

		// Assert
		Assert.Equal(recorded.Output, replayed.Output);
		Assert.True(replayed.Committed);
		Assert.Equal(took + TimeSpan.FromSeconds(3), clock.Elapsed);
	}

	/// <summary>
	/// Verifies what fuzzy mode adds to the other modes: a session that writes its lines in another order than the recording holds them is answered line by line from the recording, and gives the answers that go with its own order, while strict mode refuses the same session
	/// at the first line that is not in the recorded place.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Replay_OfTheLinesInAnotherOrderInFuzzyMode_IsAnsweredLineByLineAndStrictRefusesTheSameSession()
	{
		// Arrange
		(_, SessionRecording recording, _) = await RecordAsync();
		string[] reversed = ["set b", "set a"];

		// Act
		ConfigResult fuzzy = await LabHost.ReplayAsync(recording, ReplayMode.Fuzzy, new ManualTimeProvider(), reversed, Ct);
		ReplayMismatchException strict = await Assert.ThrowsAsync<ReplayMismatchException>(() => LabHost.ReplayAsync(recording, ReplayMode.Strict, new ManualTimeProvider(), reversed, Ct));

		// Assert
		Assert.Equal(REVERSED_OUTPUT, fuzzy.Output);
		Assert.True(fuzzy.Committed);
		Assert.Contains("- expected: set a", strict.Message, StringComparison.Ordinal);
		Assert.Contains("+ actual:   set b", strict.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a session that writes fewer lines than the recording holds fails with a mismatch in strict and in tolerant mode, which compare the whole stream, and that fuzzy mode answers the lines that the session does write and leaves the recorded line that it never
	/// writes unused.
	/// </summary>
	/// <param name="mode">The mode of the replay.</param>
	/// <param name="named">The name of the mode as the message of the mismatch gives it, or <see langword="null"/> when the replay is expected to succeed.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(ReplayMode.Strict, "(strict mode)")]
	[InlineData(ReplayMode.Tolerant, "(tolerant mode)")]
	[InlineData(ReplayMode.Fuzzy, null)]
	public async Task Replay_OfASessionThatWritesFewerLinesThanTheRecording_FailsInTheModesThatCompareTheStream(ReplayMode mode, string? named)
	{
		// Arrange
		(_, SessionRecording recording, _) = await RecordAsync();

		// Act
		Task<ConfigResult> replay = LabHost.ReplayAsync(recording, mode, new ManualTimeProvider(), ["set a"], Ct);

		// Assert
		if (named is null)
		{
			ConfigResult replayed = await replay;
			Assert.Equal(FEWER_OUTPUT, replayed.Output);
			Assert.True(replayed.Committed);
			return;
		}

		ReplayMismatchException mismatch = await Assert.ThrowsAsync<ReplayMismatchException>(() => replay);
		Assert.Contains(named, mismatch.Message, StringComparison.Ordinal);
		Assert.Contains("- expected: set b", mismatch.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a session that writes more lines than the recording holds fails with a mismatch in every mode, and that the exception shows the line that the recording does not have.
	/// </summary>
	/// <param name="mode">The mode of the replay.</param>
	/// <param name="named">The name of the mode as the message of the mismatch gives it.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(ReplayMode.Strict, "(strict mode)")]
	[InlineData(ReplayMode.Tolerant, "(tolerant mode)")]
	[InlineData(ReplayMode.Fuzzy, "(fuzzy mode)")]
	public async Task Replay_OfASessionThatWritesALineTheRecordingDoesNotHave_FailsWithAMismatchInEveryMode(ReplayMode mode, string named)
	{
		// Arrange
		(_, SessionRecording recording, _) = await RecordAsync();

		// Act
		ReplayMismatchException mismatch = await Assert.ThrowsAsync<ReplayMismatchException>(() =>
			LabHost.ReplayAsync(recording, mode, new ManualTimeProvider(), ["set a", "set b", "set c"], Ct));

		// Assert
		Assert.Contains(named, mismatch.Message, StringComparison.Ordinal);
		Assert.Contains("set c", mismatch.Message, StringComparison.Ordinal);
	}
}
