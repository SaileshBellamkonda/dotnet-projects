// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The parts of the recorder that need no device: the fixed session id of each platform, the normalisation of a recording (the fixed id in the header, the scrubbed reads, everything else as recorded), the writing of a transcript (the same bytes for the same recording), and the
/// switch that keeps CI and the plain Docker tier from writing a file.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FixtureRecorderTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Verifies the fixed session id of each platform against fixed literals (the first sixteen bytes of the SHA-256 of a fixed text with the name), so a change of the derivation changes every committed header.</summary>
	/// <param name="name">The name of the platform.</param>
	/// <param name="expected">The session id, as 32 hexadecimal digits.</param>
	[Theory]
	[InlineData("linux", "67dc3daf62e91745d4ba6d97522ac8f4")]
	[InlineData("frr", "a10b82c29abcd86925262048836522d9")]
	[InlineData("nokia-srl", "ad64944fe4dfa52e95e5643225df156d")]
	[InlineData("vyos", "f860da6b27f2dc0de2191fd0278ce494")]
	[InlineData("mikrotik", "373e8c13ad8358697ee94da86cd619ee")]
	public void SessionId_OfAPlatform_IsTheFixedGuid(string name, string expected)
	{
		// Act
		Guid id = RecordedFixtures.SessionId(name);

		// Assert
		Assert.Equal(expected, id.ToString("N", CultureInfo.InvariantCulture));
	}

	/// <summary>Verifies that the normalised recording carries the fixed session id, scrubbed read texts, and the offsets, directions, device type and write texts of the recording that was made.</summary>
	[Fact]
	public void Normalize_ARecording_GivesTheFixedIdAndScrubbedReadsAndKeepsTheRest()
	{
		// Arrange
		SessionRecording recording = Recording(
			new TranscriptEntry(TimeSpan.FromMilliseconds(12), TranscriptDirection.Read, "eth0 02:42:ac:14:14:02\r\nuser@8f3a1c2d9e0b:~$ "),
			new TranscriptEntry(TimeSpan.FromMilliseconds(40), TranscriptDirection.Write, "hostname\r"),
			new TranscriptEntry(TimeSpan.FromMilliseconds(70), TranscriptDirection.Close, null));

		// Act
		SessionRecording normalized = FixtureRecorder.Normalize(recording, RecordedPlatforms.Linux, new FixtureScrubber(["8f3a1c2d9e0b"]));

		// Assert
		Assert.Equal(new Guid("67dc3daf62e91745d4ba6d97522ac8f4"), normalized.Session.SessionId);
		Assert.Equal("linux", normalized.Session.DeviceType);
		Assert.Equal(
			[
				new TranscriptEntry(TimeSpan.FromMilliseconds(12), TranscriptDirection.Read, "eth0 00:00:00:00:00:00\r\nuser@lab-host:~$ "),
				new TranscriptEntry(TimeSpan.FromMilliseconds(40), TranscriptDirection.Write, "hostname\r"),
				new TranscriptEntry(TimeSpan.FromMilliseconds(70), TranscriptDirection.Close, null),
			],
			normalized.Entries);
	}

	/// <summary>Verifies that a recording that cannot be replayed is refused before anything is scrubbed: one that ended at its size limit, one with several segments, and one that holds a text that was cut.</summary>
	[Fact]
	public void Normalize_ARecordingThatCannotBeReplayed_IsRefused()
	{
		// Arrange
		TranscriptEntry read = new(TimeSpan.Zero, TranscriptDirection.Read, "$ ");
		SessionRecording truncated = Recording(read) with { IsTruncated = true };
		SessionRecording segmented = Recording(read) with { SegmentCount = 2 };
		SessionRecording cut = Recording(read with { OriginalLength = 20_000 });
		FixtureScrubber scrubber = new();
		SessionRecording[] cases = [truncated, segmented, cut];

		// Act
		InvalidOperationException[] refusals = [.. cases.Select(recording => Assert.Throws<InvalidOperationException>(() => FixtureRecorder.Normalize(recording, RecordedPlatforms.Frr, scrubber)))];

		// Assert
		Assert.All(refusals, refusal => Assert.Contains("frr", refusal.Message, StringComparison.Ordinal));
	}

	/// <summary>Verifies that a transcript that is written and read back holds the entries that were written, in one file with the name that was asked for, and that the same recording gives the same bytes twice, whatever the clock of the machine.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_ARecording_ReadsBackEqualAndGivesTheSameBytesTwice()
	{
		// Arrange
		SessionRecording recording = FixtureRecorder.Normalize(
			Recording(
				new TranscriptEntry(TimeSpan.FromMilliseconds(12), TranscriptDirection.Read, "banner\r\nuser@lab-host:~$ "),
				new TranscriptEntry(TimeSpan.FromMilliseconds(40), TranscriptDirection.Write, "uname\r"),
				new TranscriptEntry(TimeSpan.FromMilliseconds(55), TranscriptDirection.Read, "uname\r\nLinux\r\nuser@lab-host:~$ "),
				new TranscriptEntry(TimeSpan.FromMilliseconds(70), TranscriptDirection.Close, null)),
			RecordedPlatforms.Linux,
			new FixtureScrubber());
		string directory = Directory.CreateTempSubdirectory("nettiller-fixture-test-").FullName;
		try
		{
			// Act
			string first = await FixtureRecorder.WriteAsync(recording, Path.Combine(directory, "first"), "linux.session.ndjson", Ct);
			string second = await FixtureRecorder.WriteAsync(recording, Path.Combine(directory, "second"), "linux.session.ndjson", Ct);
			SessionRecording read = await TranscriptReader.ReadFilesAsync([first], Ct);

			// Assert
			Assert.Equal(Path.Combine(directory, "first", "linux.session.ndjson"), first);
			Assert.Equal([first], Directory.GetFiles(Path.Combine(directory, "first")));
			Assert.Equal(await File.ReadAllBytesAsync(first, Ct), await File.ReadAllBytesAsync(second, Ct));
			Assert.Equal(recording.Session.SessionId, read.Session.SessionId);
			Assert.Equal(recording.Entries, read.Entries);
			Assert.False(read.IsTruncated);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	/// <summary>Verifies that the record switch reads the full path of a trimmed value and is off for a value that is not set, empty or blank. The name of the variable is pinned.</summary>
	/// <param name="value">The value of the variable.</param>
	/// <param name="expected">The directory, or <see langword="null"/> for off.</param>
	[Theory]
	[InlineData(null, null)]
	[InlineData("", null)]
	[InlineData("   ", null)]
	public void RecordDirectoryOf_ABlankValue_IsOff(string? value, string? expected)
	{
		// Act
		string? directory = LiveClient.RecordDirectoryOf(value);

		// Assert
		Assert.Equal(expected, directory);
		Assert.Equal("NETTILLER_IT_RECORD", LiveClient.RECORD_VARIABLE);
	}

	/// <summary>Verifies that a value that names a directory is trimmed and made absolute.</summary>
	[Fact]
	public void RecordDirectoryOf_ADirectory_IsTheTrimmedFullPath()
	{
		// Arrange
		string directory = Path.Combine(Path.GetTempPath(), "nettiller-record-switch");

		// Act
		string? on = LiveClient.RecordDirectoryOf("  " + directory + "  ");

		// Assert
		Assert.Equal(directory, on);
	}

	private static SessionRecording Recording(params IReadOnlyList<TranscriptEntry> entries) => new()
	{
		Session = new TranscriptSessionInfo { SessionId = Guid.NewGuid(), DeviceType = "linux" },
		Entries = entries,
	};
}
