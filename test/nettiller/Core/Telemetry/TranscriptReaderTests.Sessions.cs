// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Files;

namespace GoldBull.NetTiller.Core.Telemetry;

public sealed partial class TranscriptReaderTests
{
	/// <summary>Verifies the round trip of one segment: what the sink wrote is what the reader returns, entry for entry, including the offsets to the tick and a close entry without text.</summary>
	[Fact]
	public async Task ReadSessionAsync_AfterTheSinkWroteOneSegment_ReturnsTheSessionAndEveryEntry()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink();
		TranscriptSessionInfo session = NewSession("cisco_ios");
		TranscriptEntry[] written =
		[
			new(TimeSpan.FromTicks(2_500), TranscriptDirection.Write, "show version\r\n"),
			new(TimeSpan.FromTicks(123_460), TranscriptDirection.Read, "Version 1.2.3 \"quoted\"\r\nrouter# "),
			new(TimeSpan.FromMilliseconds(30), TranscriptDirection.Read, "line1\r\nline2\nline3\rtab\there \u001b[31mred\u001b[0m \u00e9\u4e2d\u2028\u2029 \ud83d\ude00 end"),
			new(TimeSpan.FromMilliseconds(31), TranscriptDirection.Error, "DeviceBusyException [DeviceBusy]"),
			new(TimeSpan.FromSeconds(2), TranscriptDirection.Close, null),
		];
		await WriteAsync(sink, session, written);

		// Act
		SessionRecording recording = await TranscriptReader.ReadSessionAsync(Root, session.SessionId, Ct);

		// Assert
		Assert.Equal(session, recording.Session);
		Assert.Equal(written, recording.Entries);
		Assert.False(recording.IsTruncated);
		Assert.Equal(1, recording.SegmentCount);
	}

	/// <summary>Verifies that the offsets survive the round trip to the tick for any offset the writer can express (a whole number of microseconds), where a conversion through a floating point millisecond would land a tick off.</summary>
	[Fact]
	public async Task ReadSessionAsync_ForManyOffsets_ReturnsEachToTheTick()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink();
		TranscriptSessionInfo session = NewSession();
		List<TranscriptEntry> written = [];
		for (int index = 0; index < 3000; index++)
		{
			written.Add(new TranscriptEntry(TimeSpan.FromTicks(((index * 7919L) + 13L) * 10L), TranscriptDirection.Read, "x"));
		}

		written.Add(new TranscriptEntry(TimeSpan.FromHours(1) + TimeSpan.FromTicks(1230), TranscriptDirection.Read, "x"));
		written.Add(new TranscriptEntry(TimeSpan.FromDays(400) + TimeSpan.FromTicks(10), TranscriptDirection.Close, null));
		await WriteAsync(sink, session, written);

		// Act
		SessionRecording recording = await TranscriptReader.ReadSessionAsync(Root, session.SessionId, Ct);

		// Assert
		Assert.Equal(written.Select(static entry => entry.Offset.Ticks), recording.Entries.Select(static entry => entry.Offset.Ticks));
	}

	/// <summary>
	/// Verifies that many segments are joined in the order of their header numbers: with at least ten files the order of the names (<c>-10</c> before <c>-2</c>) differs from the order of the segments, and the files given to the reader in
	/// any order still give the entries in the order they were written.
	/// </summary>
	[Fact]
	public async Task ReadSessionAsync_AfterTheSinkRotatedManyTimes_JoinsTheSegmentsByTheirHeaderNumber()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink(4096, maxFiles: 64);
		TranscriptSessionInfo session = NewSession();
		TranscriptEntry[] written = [.. Enumerable.Range(0, 140).Select(static index => new TranscriptEntry(TimeSpan.FromMilliseconds(index), TranscriptDirection.Read, $"{index:D4}-" + new string('x', 450)))];
		await WriteAsync(sink, session, written);
		string[] files = Files();
		Assert.True(files.Length >= 11, $"{files.Length} files were written.");
		Assert.NotEqual(files.OrderBy(SegmentOfName), files);

		// Act
		SessionRecording bySession = await TranscriptReader.ReadSessionAsync(Root, session.SessionId, Ct);
		SessionRecording byScrambledFiles = await TranscriptReader.ReadFilesAsync(files.OrderByDescending(static path => path, StringComparer.Ordinal), Ct);
		SessionRecording byNameOrder = await TranscriptReader.ReadFilesAsync(files, Ct);

		// Assert
		Assert.Equal(written, bySession.Entries);
		Assert.Equal(written, byScrambledFiles.Entries);
		Assert.Equal(written, byNameOrder.Entries);
		Assert.Equal(files.Length, bySession.SegmentCount);
		Assert.Equal(session, bySession.Session);
		Assert.False(bySession.IsTruncated);
	}

	/// <summary>Verifies that the header decides, not the name: files whose names carry the numbers the other way round are still joined in the order of their headers.</summary>
	[Fact]
	public async Task ReadSessionAsync_WhenTheNamesDisagreeWithTheHeaders_FollowsTheHeaders()
	{
		// Arrange
		_ = WriteFile(FileName(_id, 1), Lines("\n", HeaderLine(_id, segment: 2), ReadLine("third"), ReadLine("fourth")));
		_ = WriteFile(FileName(_id, 2), Lines("\n", HeaderLine(_id, segment: 1), ReadLine("first"), ReadLine("second")));
		_ = WriteFile(FileName(_id, 3), Lines("\n", HeaderLine(_id, segment: 3), ReadLine("fifth"), EndLine()));

		// Act
		SessionRecording recording = await TranscriptReader.ReadSessionAsync(Root, _id, Ct);

		// Assert
		Assert.Equal(["first", "second", "third", "fourth", "fifth"], recording.Entries.Select(static entry => entry.Text));
		Assert.Equal(3, recording.SegmentCount);
		Assert.True(recording.IsTruncated);
	}

	/// <summary>Verifies that a second session in the same directory is ignored and read on its own.</summary>
	[Fact]
	public async Task ReadSessionAsync_WithAnotherSessionInTheDirectory_ReadsOnlyTheRequestedOne()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink(4096, maxFiles: 8);
		TranscriptSessionInfo first = NewSession("linux");
		TranscriptSessionInfo second = NewSession("junos");
		TranscriptEntry[] firstEntries = [.. Enumerable.Range(0, 30).Select(static index => new TranscriptEntry(TimeSpan.FromMilliseconds(index), TranscriptDirection.Read, $"first-{index:D3}-" + new string('a', 300)))];
		TranscriptEntry[] secondEntries = [new(TimeSpan.FromMilliseconds(5), TranscriptDirection.Write, "second")];
		await WriteAsync(sink, first, firstEntries);
		await WriteAsync(sink, second, secondEntries);

		// Act
		SessionRecording firstRecording = await TranscriptReader.ReadSessionAsync(Root, first.SessionId, Ct);
		SessionRecording secondRecording = await TranscriptReader.ReadSessionAsync(Root, second.SessionId, Ct);

		// Assert
		Assert.Equal(firstEntries, firstRecording.Entries);
		Assert.True(firstRecording.SegmentCount > 1);
		Assert.Equal(secondEntries, secondRecording.Entries);
		Assert.Equal(1, secondRecording.SegmentCount);
		Assert.Equal("junos", secondRecording.Session.DeviceType);
	}

	/// <summary>Verifies that a session with no file is reported with a fixed message that carries neither the path nor the identifier, and that a missing directory is the usual exception.</summary>
	[Fact]
	public async Task ReadSessionAsync_WithoutAFileOfTheSession_Throws()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink();
		await WriteAsync(sink, NewSession(), [new TranscriptEntry(TimeSpan.Zero, TranscriptDirection.Read, "other session")]);
		Guid missing = Guid.CreateVersion7();

		// Act
		FileNotFoundException notFound = await Assert.ThrowsAsync<FileNotFoundException>(async () => await TranscriptReader.ReadSessionAsync(Root, missing, Ct));

		// Assert
		Assert.Equal(TranscriptNdjson.NO_FILES_MESSAGE, notFound.Message);
		Assert.DoesNotContain(missing.ToString("N"), notFound.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(_temp.Path, notFound.ToString(), StringComparison.Ordinal);
		await Assert.ThrowsAsync<DirectoryNotFoundException>(async () => await TranscriptReader.ReadSessionAsync(_temp.Combine("missing"), missing, Ct));
	}

	/// <summary>Verifies that a file whose name carries the identifier of the session but whose header names another session is refused and not skipped.</summary>
	[Fact]
	public async Task ReadSessionAsync_WhenAFileHeaderNamesAnotherSession_IsRefused()
	{
		// Arrange
		Guid other = Guid.CreateVersion7();
		_ = WriteFile(FileName(_id, 1), Lines("\n", HeaderLine(other), J("{'t':1,'d':'read','x':'x'}")));

		// Act
		InvalidDataException refusal = await RefusedAsync(async () => await TranscriptReader.ReadSessionAsync(Root, _id, Ct));

		// Assert
		Assert.Equal(TranscriptNdjson.REQUESTED_SESSION_MESSAGE, refusal.Message);
		Assert.DoesNotContain(other.ToString("N"), refusal.ToString(), StringComparison.Ordinal);
	}

	/// <summary>Verifies that a transcript that is still open is readable up to what the sink flushed (an error entry flushes at once): the files are opened with sharing.</summary>
	[Fact]
	public async Task ReadSessionAsync_WhileTheTranscriptIsStillOpen_ReadsWhatWasFlushed()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink();
		TranscriptSessionInfo session = NewSession();
		await using ISessionTranscript transcript = await sink.OpenAsync(session, Ct);
		await transcript.AppendAsync(new TranscriptEntry(TimeSpan.FromMilliseconds(1), TranscriptDirection.Read, "before"), Ct);
		await transcript.AppendAsync(new TranscriptEntry(TimeSpan.FromMilliseconds(2), TranscriptDirection.Error, "DeviceBusyException"), Ct);

		// Act
		SessionRecording recording = await TranscriptReader.ReadSessionAsync(Root, session.SessionId, Ct);

		// Assert
		Assert.Equal(["before", "DeviceBusyException"], recording.Entries.Select(static entry => entry.Text));
	}

	/// <summary>
	/// Verifies the documented limit of reading a transcript that is still written: a last line that the writer has flushed only in part is refused with the fixed message, because the reader cannot tell it from a damaged line,
	/// and the same file reads once the line is complete.
	/// </summary>
	[Fact]
	public async Task ReadFilesAsync_WhileTheWriterHasFlushedHalfOfTheLastLine_IsRefusedUntilTheLineIsComplete()
	{
		// Arrange
		string path = WriteFile(FileName(_id, 1), Lines("\n", HeaderLine(_id), ReadLine("whole")));
		string entry = ReadLine(PLANTED);
		string firstHalf = entry[..(entry.Length / 2)];
		await using FileStream writer = new(path, new FileStreamOptions { Mode = FileMode.Append, Access = FileAccess.Write, Share = FileShare.Read, Options = FileOptions.Asynchronous, BufferSize = 0 });
		await writer.WriteAsync(_utf8.GetBytes(firstHalf), Ct);

		// Act
		InvalidDataException refusal = await RefusedAsync(async () => await TranscriptReader.ReadFilesAsync([path], Ct));
		await writer.WriteAsync(_utf8.GetBytes(entry[firstHalf.Length..] + "\n"), Ct);
		SessionRecording completed = await TranscriptReader.ReadFilesAsync([path], Ct);

		// Assert
		Assert.Equal(TranscriptNdjson.ENTRY_INVALID_MESSAGE, refusal.Message);
		Assert.Equal(["whole", PLANTED], completed.Entries.Select(static recorded => recorded.Text));
	}

	/// <summary>Verifies the cut: an entry the sink shortened comes back with its original length, one that fitted comes back without, and an entry that already carries an original length keeps it through a write and a read.</summary>
	[Fact]
	public async Task ReadSessionAsync_WithCutEntries_ReturnsTheOriginalLength()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink(maxEntryChars: 100);
		TranscriptSessionInfo session = NewSession();
		await WriteAsync(
			sink,
			session,
			[
				new TranscriptEntry(TimeSpan.FromMilliseconds(1), TranscriptDirection.Read, new string('a', 250)),
				new TranscriptEntry(TimeSpan.FromMilliseconds(2), TranscriptDirection.Read, new string('b', 100)),
				new TranscriptEntry(TimeSpan.FromMilliseconds(3), TranscriptDirection.Read, "short") { OriginalLength = 500 },
				new TranscriptEntry(TimeSpan.FromMilliseconds(4), TranscriptDirection.Read, new string('c', 150)) { OriginalLength = 400 },
				new TranscriptEntry(TimeSpan.FromMilliseconds(5), TranscriptDirection.Read, "whole") { OriginalLength = 3 },
			]);

		// Act
		SessionRecording recording = await TranscriptReader.ReadSessionAsync(Root, session.SessionId, Ct);

		// Assert
		Assert.Equal(
			[
				new TranscriptEntry(TimeSpan.FromMilliseconds(1), TranscriptDirection.Read, new string('a', 100)) { OriginalLength = 250 },
				new TranscriptEntry(TimeSpan.FromMilliseconds(2), TranscriptDirection.Read, new string('b', 100)),
				new TranscriptEntry(TimeSpan.FromMilliseconds(3), TranscriptDirection.Read, "short") { OriginalLength = 500 },
				new TranscriptEntry(TimeSpan.FromMilliseconds(4), TranscriptDirection.Read, new string('c', 100)) { OriginalLength = 400 },
				new TranscriptEntry(TimeSpan.FromMilliseconds(5), TranscriptDirection.Read, "whole"),
			],
			recording.Entries);
	}

	/// <summary>Verifies that an entry that was read can be appended to a sink and read again unchanged: one entry model, both ways.</summary>
	[Fact]
	public async Task ReadSessionAsync_AfterReadEntriesWereWrittenAgain_ReturnsThemUnchanged()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink(maxEntryChars: 100);
		TranscriptSessionInfo first = NewSession();
		await WriteAsync(
			sink,
			first,
			[
				new TranscriptEntry(TimeSpan.FromMilliseconds(1), TranscriptDirection.Write, "show clock\r\n"),
				new TranscriptEntry(TimeSpan.FromMilliseconds(2), TranscriptDirection.Read, new string('a', 250)),
				new TranscriptEntry(TimeSpan.FromMilliseconds(3), TranscriptDirection.Close, null),
			]);
		SessionRecording firstRecording = await TranscriptReader.ReadSessionAsync(Root, first.SessionId, Ct);
		TranscriptSessionInfo second = NewSession();

		// Act
		await WriteAsync(sink, second, firstRecording.Entries);
		SessionRecording secondRecording = await TranscriptReader.ReadSessionAsync(Root, second.SessionId, Ct);

		// Assert
		Assert.Equal(firstRecording.Entries, secondRecording.Entries);
		Assert.Equal(250, secondRecording.Entries[1].OriginalLength);
	}

	/// <summary>Verifies the size limit: a transcript that hit it ends with the marker, the reader says so, and the entries that fitted come back.</summary>
	[Fact]
	public async Task ReadSessionAsync_AfterTheSizeLimit_SetsIsTruncated()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink(4096, maxFiles: 2);
		TranscriptSessionInfo session = NewSession();
		TranscriptEntry[] offered = [.. Enumerable.Range(0, 100).Select(static index => new TranscriptEntry(TimeSpan.FromMilliseconds(index), TranscriptDirection.Read, $"{index:D3}-" + new string('x', 450)))];
		await WriteAsync(sink, session, offered);

		// Act
		SessionRecording recording = await TranscriptReader.ReadSessionAsync(Root, session.SessionId, Ct);

		// Assert
		Assert.True(recording.IsTruncated);
		Assert.Equal(2, recording.SegmentCount);
		Assert.InRange(recording.Entries.Count, 5, 99);
		Assert.Equal(offered.Take(recording.Entries.Count), recording.Entries);
	}
}
