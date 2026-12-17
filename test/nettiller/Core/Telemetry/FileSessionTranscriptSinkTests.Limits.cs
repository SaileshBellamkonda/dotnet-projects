// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Files;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Telemetry;

public sealed partial class FileSessionTranscriptSinkTests
{
	/// <summary>
	/// Verifies that an entry longer than the limit is cut to the limit and records its original length.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WithTextLongerThanTheLimit_CutsItAndRecordsTheLength()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink(maxEntryChars: 100);

		// Act
		await using (ISessionTranscript transcript = await sink.OpenAsync(Session(), Ct))
		{
			await transcript.AppendAsync(Entry(new string('a', 250)), Ct);
			await transcript.AppendAsync(Entry(new string('b', 100)), Ct);
		}

		// Assert
		string[] lines = Lines(Assert.Single(Files()));
		using JsonDocument cut = JsonDocument.Parse(lines[1]);
		Assert.Equal(100, cut.RootElement.GetProperty("x").GetString()!.Length);
		Assert.Equal(250, cut.RootElement.GetProperty("cut").GetInt32());
		using JsonDocument whole = JsonDocument.Parse(lines[2]);
		Assert.False(whole.RootElement.TryGetProperty("cut", out _));
	}

	/// <summary>
	/// Verifies that an entry which carries the original length of its text is written with that length as the cut marker, so that an entry that was read from a transcript is written again as it was: the length counts when
	/// it is greater than the text, and is ignored when it is not.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WithAnEntryThatCarriesItsOriginalLength_RecordsItAsTheCut()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink(maxEntryChars: 100);

		// Act
		await using (ISessionTranscript transcript = await sink.OpenAsync(Session(), Ct))
		{
			await transcript.AppendAsync(new TranscriptEntry(TimeSpan.FromMilliseconds(1.5), TranscriptDirection.Read, "short") { OriginalLength = 500 }, Ct);
			await transcript.AppendAsync(new TranscriptEntry(TimeSpan.FromMilliseconds(1.5), TranscriptDirection.Read, "whole") { OriginalLength = 3 }, Ct);
			await transcript.AppendAsync(new TranscriptEntry(TimeSpan.FromMilliseconds(1.5), TranscriptDirection.Read, new string('a', 250)) { OriginalLength = 400 }, Ct);
			await transcript.AppendAsync(new TranscriptEntry(TimeSpan.FromMilliseconds(1.5), TranscriptDirection.Read, new string('b', 250)) { OriginalLength = 100 }, Ct);
		}

		// Assert
		string[] lines = Lines(Assert.Single(Files()));
		Assert.Equal("{\"t\":1.5,\"d\":\"read\",\"x\":\"short\",\"cut\":500}", lines[1]);
		Assert.Equal("{\"t\":1.5,\"d\":\"read\",\"x\":\"whole\"}", lines[2]);
		Assert.Equal("{\"t\":1.5,\"d\":\"read\",\"x\":\"" + new string('a', 100) + "\",\"cut\":400}", lines[3]);
		Assert.Equal("{\"t\":1.5,\"d\":\"read\",\"x\":\"" + new string('b', 100) + "\",\"cut\":250}", lines[4]);
	}

	/// <summary>
	/// Verifies the bounds: a session writes at most the configured number of files of at most the configured size, no entry is split between two files, the last file ends with the marker, later entries are dropped, and the
	/// limit is reported once at Information.
	/// </summary>
	[Fact]
	public async Task AppendAsync_PastTheLimits_RotatesThenEndsWithAMarkerAndDropsTheRest()
	{
		// Arrange
		const int MaxBytes = 4096;
		FileSessionTranscriptSink sink = NewSink(MaxBytes, maxFiles: 3);
		TranscriptSessionInfo session = Session();

		// Act
		await using (ISessionTranscript transcript = await sink.OpenAsync(session, Ct))
		{
			for (int index = 0; index < 200; index++)
			{
				await transcript.AppendAsync(Entry(new string((char)('a' + (index % 26)), 500)), Ct);
			}
		}

		// Assert
		string[] files = Files();
		Assert.Equal(3, files.Length);
		Assert.All(files, path => Assert.True(new FileInfo(path).Length <= MaxBytes, $"{Path.GetFileName(path)} is {new FileInfo(path).Length} bytes."));
		Assert.Equal([1, 2, 3], files.Select(static path => Path.GetFileNameWithoutExtension(path)).Select(static name => int.Parse(name[(name.LastIndexOf('-') + 1)..], CultureInfo.InvariantCulture)));
		Assert.Equal("{\"end\":\"size-limit\"}", Lines(files[^1])[^1]);
		SessionRecording recording = await TranscriptReader.ReadSessionAsync(Root, session.SessionId, Ct);
		Assert.Equal(3, recording.SegmentCount);
		Assert.True(recording.IsTruncated);
		Assert.True(recording.Entries.Count is > 10 and < 200, $"{recording.Entries.Count} events were kept.");
		LoggedEvent limit = Assert.Single(_logger.Events, static e => e.EventId == 9101);
		Assert.Equal(LogLevel.Information, limit.Level);
		Assert.Equal(3, limit.State["Segments"]);
		Assert.Equal(3L * MaxBytes, limit.State["MaxBytes"]);
		Assert.Equal(3, _logger.Events.Count(static e => e.EventId == 9102));
	}

	/// <summary>
	/// Verifies that a flood of the largest possible entries never makes a file larger than its limit: an entry is cut so that it always fits an empty file.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WithHugeEntriesOfControlCharacters_NeverExceedsTheFileLimit()
	{
		// Arrange
		const int MaxBytes = 4096;
		FileSessionTranscriptSink sink = NewSink(MaxBytes, maxFiles: 2, maxEntryChars: 1024 * 1024);
		string worst = new('\u0001', 100_000);

		// Act
		await using (ISessionTranscript transcript = await sink.OpenAsync(Session(), Ct))
		{
			for (int index = 0; index < 20; index++)
			{
				await transcript.AppendAsync(Entry(worst), Ct);
			}
		}

		// Assert
		string[] files = Files();
		Assert.NotEmpty(files);
		Assert.All(files, path => Assert.True(new FileInfo(path).Length <= MaxBytes));
		Assert.True(files.Length <= 2);

		// Every line of every file follows the format: the reader refuses anything else.
		SessionRecording recording = await TranscriptReader.ReadFilesAsync(files, Ct);
		Assert.NotEmpty(recording.Entries);
	}
}
