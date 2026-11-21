// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Consumer;

/// <summary>
/// Consumer-style tests of recording a session: what a project that references the test-support package writes to capture the session of its own code against the in-memory device, so that the session can be replayed later.
/// </summary>
/// <remarks>
/// The tests use only the public surface of the packages: the builder verbs, the decorator verb, the client and the reader of recordings. Every expected text is a literal.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RecordingConsumerTests : IDisposable
{
	// The time that the session of these tests takes on the manual clock. It is the client's own waiting and not a promise of the package: the client waits 200 milliseconds for the prompt after each of two probe lines before it writes its first command, and the in-memory
	// device moves the clock by what the client waits. The recording holds the same numbers (the first entry at 0, the last at this time), which is what these tests read it for.
	private const int SESSION_MILLISECONDS = 400;

	// A password of the host that the session writes into a line: the recording has to hold it masked and never in the clear.
	private const string SECRET = "p4ssw0rd-lab";

	private readonly string _directory = Path.Combine(Path.GetTempPath(), "nettiller-consumer-recording-" + Guid.NewGuid().ToString("N"));

	/// <inheritdoc/>
	public void Dispose()
	{
		if (Directory.Exists(_directory))
		{
			Directory.Delete(_directory, recursive: true);
		}
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a session on the in-memory device leaves one recording in the recordings folder of the session log directory, that the recording is a command-line transcript of the device type that was called, and that it holds the lines the session wrote, in order,
	/// and the answer of the device to the commit.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Recording_OfASessionOnTheFakeDevice_HoldsTheLinesTheSessionWroteAndTheAnswerToTheCommit()
	{
		// Arrange
		ManualTimeProvider clock = new();

		// Act
		(ConfigResult result, string[] files) = await LabHost.RecordAsync(_directory, clock, Ct);
		SessionRecording recording = await TranscriptReader.ReadFilesAsync(files, Ct);

		// Assert
		Assert.True(result.Committed);
		_ = Assert.Single(files);
		Assert.Equal(TranscriptKind.Cli, recording.Session.Kind);
		Assert.Equal("lab_candidate", recording.Session.DeviceType);
		Assert.False(recording.IsTruncated);
		Assert.Equal(["configure\n", "set a\n", "set b\n", "commit\n", "exit\n", "exit\n"], recording.Entries.Where(static entry => entry.Direction == TranscriptDirection.Write && entry.Text != "\n").Select(static entry => entry.Text));
		Assert.Contains("commit\r\ncommit complete\r\nlab1.example.test(cfg)#", string.Concat(recording.Entries.Where(static entry => entry.Direction == TranscriptDirection.Read).Select(static entry => entry.Text)), StringComparison.Ordinal);
		Assert.Equal(TranscriptDirection.Close, recording.Entries[^1].Direction);
	}

	/// <summary>
	/// Verifies that the recording carries the time of the session on the manual clock and not the time of the wall: the last entry is at the offset that the clock stood at when the session ended, which the device moved while the session waited for its prompts.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Recording_OfASessionOnTheFakeDevice_IsTimedByTheManualClock()
	{
		// Arrange
		ManualTimeProvider clock = new();

		// Act
		(_, string[] files) = await LabHost.RecordAsync(_directory, clock, Ct);
		SessionRecording recording = await TranscriptReader.ReadFilesAsync(files, Ct);

		// Assert
		Assert.Equal(TimeSpan.FromMilliseconds(SESSION_MILLISECONDS), clock.Elapsed);
		Assert.Equal(TimeSpan.FromMilliseconds(SESSION_MILLISECONDS), recording.Entries[^1].Offset);
		Assert.Equal(TimeSpan.Zero, recording.Entries[0].Offset);
	}

	/// <summary>
	/// Verifies that a recording never holds a password of the host in the clear: a session that writes the password into a configuration line (a note that no built-in rule of the package would mask by its words), and reads it back in the echo of the device, leaves a recording in which both the written line and the echo carry the mask of the
	/// package instead of the password.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Recording_OfASessionThatWritesThePasswordOfTheHost_HoldsTheMaskAndNotThePassword()
	{
		// Arrange
		ManualTimeProvider clock = new();

		// Act
		(ConfigResult result, string[] files) = await LabHost.RecordAsync(_directory, clock, Ct, ["set note " + SECRET], static options =>
		{
			options.Username = "netops";
			options.Password = SECRET;
		});
		string recorded = await File.ReadAllTextAsync(Assert.Single(files), Ct);

		// Assert
		Assert.True(result.Committed);
		Assert.DoesNotContain(SECRET, recorded, StringComparison.Ordinal);
		Assert.Contains("set note ********\\n", recorded, StringComparison.Ordinal);
		Assert.Contains("set note ********\\r\\nlab1.example.test(cfg)#", recorded, StringComparison.Ordinal);
	}
}
