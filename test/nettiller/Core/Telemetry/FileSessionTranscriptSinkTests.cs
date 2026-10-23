// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Files;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Tests of <see cref="FileSessionTranscriptSink"/>: the format and the names of the files, the bounds, scrubbed text only, many writers at once, disposal, the isolation of failures from the session, and the confinement to the
/// directory.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class FileSessionTranscriptSinkTests : IDisposable
{
	private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	private static readonly string[] _directoryFailures = ["IOException", "DirectoryNotFoundException", "UnauthorizedAccessException"];

	private readonly TempDirectory _temp = new();

	private readonly ManualTimeProvider _time = new();

	private readonly EventLogger _logger = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private string Root => _temp.Combine("transcripts");

	[GeneratedRegex(@"^\d{8}T\d{6}Z-[0-9a-f]{32}-\d+\.ndjson$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex FileNamePattern();

	/// <inheritdoc/>
	public void Dispose() => _temp.Dispose();

	private FileSessionTranscriptSink NewSink(int maxFileBytes = SessionTranscriptFileOptions.DEFAULT_MAX_FILE_BYTES, int maxFiles = SessionTranscriptFileOptions.DEFAULT_MAX_FILES_PER_SESSION, int maxEntryChars = SessionTranscriptFileOptions.DEFAULT_MAX_ENTRY_CHARS, string? directory = null) =>
		new(
			new SessionTranscriptFileOptions { Directory = directory ?? Root, MaxFileBytes = maxFileBytes, MaxFilesPerSession = maxFiles, MaxEntryChars = maxEntryChars },
			_time,
			_logger);

	private static TranscriptSessionInfo Session(string deviceType = "linux", Guid? id = null) =>
		new() { SessionId = id ?? Guid.CreateVersion7(), DeviceType = deviceType };

	private static TranscriptEntry Entry(string text, TranscriptDirection direction = TranscriptDirection.Read, double milliseconds = 1.5) =>
		new(TimeSpan.FromMilliseconds(milliseconds), direction, text);

	private string[] Files() => Directory.Exists(Root) ? [.. Directory.GetFiles(Root).Order(StringComparer.Ordinal)] : [];

	private static string[] Lines(string path)
	{
		using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		using StreamReader reader = new(stream, _strictUtf8);
		return [.. reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries)];
	}

	/// <summary>
	/// Verifies that opening a transcript creates nothing: a connection that fails before anything is read leaves no file and not even the directory.
	/// </summary>
	[Fact]
	public async Task OpenAsync_CreatesNothingUntilTheFirstEntry()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink();

		// Act
		await using ISessionTranscript transcript = await sink.OpenAsync(Session(), Ct);

		// Assert
		Assert.False(Directory.Exists(Root));
		Assert.Empty(_logger.Events);
	}

	/// <summary>
	/// Verifies the name of the file (a time, the session id without dashes, and the number of the file; no host and no device name), the header line, and the event lines.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WritesTheHeaderAndTheEvents_InAFileNamedByTimeAndSessionId()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink();
		Guid id = Guid.CreateVersion7();

		// Act
		await using (ISessionTranscript transcript = await sink.OpenAsync(Session("cisco_ios", id), Ct))
		{
			await transcript.AppendAsync(Entry("show version\r\n", TranscriptDirection.Write, 0.25), Ct);
			await transcript.AppendAsync(Entry("Version 1.2.3 \"quoted\"\r\nrouter# ", TranscriptDirection.Read, 12.3456), Ct);
			await transcript.AppendAsync(new TranscriptEntry(TimeSpan.FromSeconds(2), TranscriptDirection.Close, null), Ct);
		}

		// Assert
		string path = Assert.Single(Files());
		Assert.Matches(FileNamePattern(), Path.GetFileName(path));
		Assert.Equal($"20260101T000000Z-{id:N}-1.ndjson", Path.GetFileName(path));
		string[] lines = Lines(path);
		Assert.Equal(4, lines.Length);
		using JsonDocument header = JsonDocument.Parse(lines[0]);
		Assert.Equal("goldbull.nettiller.transcript/1", header.RootElement.GetProperty("schema").GetString());
		Assert.Equal("cli", header.RootElement.GetProperty("kind").GetString());
		Assert.Equal("cisco_ios", header.RootElement.GetProperty("deviceType").GetString());
		Assert.Equal(id.ToString("N"), header.RootElement.GetProperty("sessionId").GetString());
		Assert.Equal(1, header.RootElement.GetProperty("segment").GetInt32());
		Assert.Equal(5, header.RootElement.EnumerateObject().Count());

		// The exact text of a header and of an entry: the reader of the transcript is tested against the same literals, so a key renamed on both sides would not go unnoticed.
		Assert.Equal($"{{\"schema\":\"goldbull.nettiller.transcript/1\",\"kind\":\"cli\",\"deviceType\":\"cisco_ios\",\"sessionId\":\"{id:N}\",\"segment\":1}}", lines[0]);
		Assert.Equal("{\"t\":0.25,\"d\":\"write\",\"x\":\"show version\\r\\n\"}", lines[1]);
		Assert.Equal("{\"t\":2000,\"d\":\"close\"}", lines[3]);

		using JsonDocument write = JsonDocument.Parse(lines[1]);
		Assert.Equal(0.25, write.RootElement.GetProperty("t").GetDouble());
		Assert.Equal("write", write.RootElement.GetProperty("d").GetString());
		Assert.Equal("show version\r\n", write.RootElement.GetProperty("x").GetString());
		using JsonDocument read = JsonDocument.Parse(lines[2]);
		Assert.Equal(12.346, read.RootElement.GetProperty("t").GetDouble());
		Assert.Equal("Version 1.2.3 \"quoted\"\r\nrouter# ", read.RootElement.GetProperty("x").GetString());
		using JsonDocument close = JsonDocument.Parse(lines[3]);
		Assert.Equal("close", close.RootElement.GetProperty("d").GetString());
		Assert.False(close.RootElement.TryGetProperty("x", out _));
	}

	/// <summary>
	/// Verifies that the file is plain ASCII with line feeds only and no byte order mark, so no text can start a new line or change how a viewer shows the file.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WritesAsciiWithoutBomOrCarriageReturnsOrEmbeddedLineBreaks()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink();
		string tricky = "line1\r\nline2\nline3\rtab\there \u001b[31mred\u001b[0m \u00e9\u4e2d\u2028\u2029 \ud83d\ude00 end";

		// Act
		await using (ISessionTranscript transcript = await sink.OpenAsync(Session(), Ct))
		{
			await transcript.AppendAsync(Entry(tricky), Ct);
		}

		// Assert
		byte[] bytes = await File.ReadAllBytesAsync(Assert.Single(Files()), Ct);
		Assert.NotEqual(0xEF, bytes[0]);
		Assert.All(bytes, static b => Assert.True(b is 0x0A or (>= 0x20 and < 0x7F), $"byte {b:X2} is not plain ASCII."));
		Assert.DoesNotContain((byte)'\r', bytes);
		string[] lines = Lines(Assert.Single(Files()));
		Assert.Equal(2, lines.Length);
		using JsonDocument entry = JsonDocument.Parse(lines[1]);
		Assert.Equal(tricky, entry.RootElement.GetProperty("x").GetString());
	}

	/// <summary>
	/// Verifies that text which is not valid UTF-16 (a surrogate without a partner) is written with the replacement character instead of failing, and that a pair cut by the length limit does not leave half of it.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WithUnpairedSurrogates_WritesTheReplacementCharacter()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink(maxEntryChars: 16);
		string lone = "a\ud800b\udc00c\ud83d\ude00d";
		string cutThroughAPair = new string('x', 15) + "\ud83d\ude00";

		// Act
		await using (ISessionTranscript transcript = await sink.OpenAsync(Session(), Ct))
		{
			await transcript.AppendAsync(Entry(lone), Ct);
			await transcript.AppendAsync(Entry(cutThroughAPair), Ct);
		}

		// Assert
		string[] lines = Lines(Assert.Single(Files()));
		using JsonDocument first = JsonDocument.Parse(lines[1]);
		Assert.Equal("a\ufffdb\ufffdc\ud83d\ude00d", first.RootElement.GetProperty("x").GetString());
		using JsonDocument second = JsonDocument.Parse(lines[2]);
		Assert.Equal(new string('x', 15), second.RootElement.GetProperty("x").GetString());
		Assert.Equal(17, second.RootElement.GetProperty("cut").GetInt32());
	}

	/// <summary>
	/// Verifies that the header names only a bounded device type: a host-like or hostile device type becomes <c>other</c> and never reaches a file name.
	/// </summary>
	[Fact]
	public async Task Session_WithAHostileDeviceType_NeverReachesTheNameOrTheHeader()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink();
		Guid id = Guid.CreateVersion7();

		// Act
		await using (ISessionTranscript transcript = await sink.OpenAsync(Session("../../etc/passwd sw01.example.com", id), Ct))
		{
			await transcript.AppendAsync(Entry("x"), Ct);
		}

		// Assert
		string path = Assert.Single(Files());
		Assert.Equal(Root, Path.GetDirectoryName(path));
		Assert.DoesNotContain("passwd", Path.GetFileName(path), StringComparison.Ordinal);
		using JsonDocument header = JsonDocument.Parse(Lines(path)[0]);
		Assert.Equal("other", header.RootElement.GetProperty("deviceType").GetString());
	}

	/// <summary>
	/// Verifies that the text is written as it is given and nothing else about the device is: a secret that the session scrubbed before it appended the entry is not in the file, and no field holds more than the entry.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WritesOnlyTheScrubbedTextItIsGiven()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink();
		const string Secret = "hunter2-secret";
		string scrubbed = "Password: ********\r\nWelcome";

		// Act
		await using (ISessionTranscript transcript = await sink.OpenAsync(Session(), Ct))
		{
			await transcript.AppendAsync(Entry(scrubbed), Ct);
		}

		// Assert
		string content = await File.ReadAllTextAsync(Assert.Single(Files()), Ct);
		Assert.DoesNotContain(Secret, content, StringComparison.Ordinal);
		Assert.Contains("Password: ********", content, StringComparison.Ordinal);
		Assert.Equal("{\"t\":1.5,\"d\":\"read\",\"x\":\"Password: ********\\r\\nWelcome\"}", Lines(Assert.Single(Files()))[1]);
	}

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

	/// <summary>
	/// Verifies that closing and error entries are flushed at once, so the end of a session that is later killed is in the file, and that other entries are flushed by disposal.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WithACloseOrErrorEntry_FlushesAtOnce()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink();
		await using ISessionTranscript transcript = await sink.OpenAsync(Session(), Ct);

		// Act
		await transcript.AppendAsync(Entry("before"), Ct);
		await transcript.AppendAsync(Entry("DeviceBusyException [DeviceBusy]", TranscriptDirection.Error), Ct);

		// Assert
		string[] lines = Lines(Assert.Single(Files()));
		Assert.Equal(3, lines.Length);
		Assert.Contains("\"d\":\"error\"", lines[2], StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that disposal flushes what is buffered, is idempotent, and that appending afterwards does nothing and does not throw.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_FlushesIsIdempotent_AndLaterAppendsAreIgnored()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink();
		ISessionTranscript transcript = await sink.OpenAsync(Session(), Ct);
		await transcript.AppendAsync(Entry("kept"), Ct);

		// Act
		await transcript.DisposeAsync();
		await transcript.DisposeAsync();
		Exception? afterwards = await Record.ExceptionAsync(async () => await transcript.AppendAsync(Entry("too late"), Ct));

		// Assert
		Assert.Null(afterwards);
		string content = await File.ReadAllTextAsync(Assert.Single(Files()), Ct);
		Assert.Contains("kept", content, StringComparison.Ordinal);
		Assert.DoesNotContain("too late", content, StringComparison.Ordinal);
		Assert.DoesNotContain(_logger.Events, static e => e.Level >= LogLevel.Warning);
	}

	/// <summary>
	/// Verifies that disposing a transcript that never received an entry creates nothing.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WithoutEntries_CreatesNothing()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink();
		ISessionTranscript transcript = await sink.OpenAsync(Session(), Ct);

		// Act
		await transcript.DisposeAsync();

		// Assert
		Assert.False(Directory.Exists(Root));
	}

	/// <summary>
	/// Verifies, with many writers at once, that every entry arrives whole, none is lost or interleaved, and the entries of each writer keep their order.
	/// </summary>
	[Fact]
	public async Task AppendAsync_FromManyThreads_WritesEveryEntryWhole()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink();
		const int Writers = 8;
		const int PerWriter = 250;
		TranscriptSessionInfo session = Session();
		await using ISessionTranscript transcript = await sink.OpenAsync(session, Ct);

		// Act
		await Task.WhenAll(Enumerable.Range(0, Writers).Select(writer => Task.Run(
			async () =>
			{
				for (int index = 0; index < PerWriter; index++)
				{
					await transcript.AppendAsync(Entry($"w{writer}-{index:D4}-" + new string('z', 40), TranscriptDirection.Write, index), CancellationToken.None);
				}
			},
			Ct)));
		await transcript.DisposeAsync();

		// Assert
		SessionRecording recording = await TranscriptReader.ReadSessionAsync(Root, session.SessionId, Ct);
		Assert.Equal(Writers * PerWriter, recording.Entries.Count);
		foreach (IGrouping<string, TranscriptEntry> writer in recording.Entries.GroupBy(static e => e.Text![..2]))
		{
			Assert.Equal(PerWriter, writer.Count());
			Assert.Equal(
				Enumerable.Range(0, PerWriter),
				writer.Select(static e => int.Parse(e.Text.AsSpan(3, 4), NumberStyles.Integer, CultureInfo.InvariantCulture)));
		}
	}

	/// <summary>
	/// Verifies that many sessions at once each get their own file.
	/// </summary>
	[Fact]
	public async Task OpenAsync_ForManySessionsAtOnce_WritesOneFileEach()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink();

		// Act
		await Task.WhenAll(Enumerable.Range(0, 20).Select(index => Task.Run(
			async () =>
			{
				await using ISessionTranscript transcript = await sink.OpenAsync(Session(), CancellationToken.None);
				await transcript.AppendAsync(Entry($"session {index}"), CancellationToken.None);
			},
			Ct)));

		// Assert
		Assert.Equal(20, Files().Length);
		Assert.Equal(20, Files().Select(static path => Path.GetFileName(path)).Distinct(StringComparer.Ordinal).Count());
	}

	/// <summary>
	/// Verifies that a token that is canceled before the append is the one case that throws, and then nothing is written.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WithACanceledToken_ThrowsAndWritesNothing()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink();
		await using ISessionTranscript transcript = await sink.OpenAsync(Session(), Ct);
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync();

		// Act and Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await transcript.AppendAsync(Entry("x"), canceled.Token));
		Assert.Empty(Files());
	}

	/// <summary>
	/// Verifies that a failure to create the directory never reaches the session: the append returns, one Warning with the exception type (not its text and not the path) is logged, and the later entries cost nothing and log
	/// nothing more.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WhenTheDirectoryCannotBeCreated_DisablesTheTranscriptAndReportsOnce()
	{
		// Arrange
		string blocker = _temp.WriteFile("blocker", [1, 2, 3]);
		FileSessionTranscriptSink sink = NewSink(directory: Path.Combine(blocker, "below-a-file"));
		await using ISessionTranscript transcript = await sink.OpenAsync(Session(), Ct);

		// Act
		Exception? first = await Record.ExceptionAsync(async () => await transcript.AppendAsync(Entry("one"), Ct));
		Exception? second = await Record.ExceptionAsync(async () => await transcript.AppendAsync(Entry("two"), Ct));
		await transcript.DisposeAsync();

		// Assert
		Assert.Null(first);
		Assert.Null(second);
		LoggedEvent warning = Assert.Single(_logger.Events);
		Assert.Equal(9100, warning.EventId);
		Assert.Equal(LogLevel.Warning, warning.Level);
		Assert.Equal(TranscriptFailureCause.Directory, warning.State["Cause"]);
		Assert.Contains((string)warning.State["ExceptionType"]!, _directoryFailures);
		Assert.DoesNotContain("blocker", warning.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(_temp.Path, warning.Message, StringComparison.Ordinal);
		Assert.Null(warning.Exception);
	}

	/// <summary>
	/// Verifies that a file that already exists is never opened or overwritten (the file is created exclusively): the transcript is disabled and the existing file is untouched.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WhenTheFileAlreadyExists_LeavesItAloneAndDisablesTheTranscript()
	{
		// Arrange
		Guid id = Guid.CreateVersion7();
		byte[] original = Encoding.UTF8.GetBytes("precious");
		string planted = _temp.WriteFile(Path.Combine("transcripts", $"20260101T000000Z-{id:N}-1.ndjson"), original);
		FileSessionTranscriptSink sink = NewSink();
		await using ISessionTranscript transcript = await sink.OpenAsync(Session(id: id), Ct);

		// Act
		Exception? thrown = await Record.ExceptionAsync(async () => await transcript.AppendAsync(Entry("overwrite me"), Ct));

		// Assert
		Assert.Null(thrown);
		Assert.Equal(original, await File.ReadAllBytesAsync(planted, Ct));
		LoggedEvent warning = Assert.Single(_logger.Events);
		Assert.Equal(9100, warning.EventId);
		Assert.Equal(TranscriptFailureCause.Open, warning.State["Cause"]);
	}

	/// <summary>
	/// Verifies the confinement: a link planted where the next file would be created, pointing outside the directory, is not followed, and the file it points to is not written.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WhenALinkIsPlantedAtTheFileName_DoesNotFollowIt()
	{
		// Arrange
		Guid id = Guid.CreateVersion7();
		string outside = _temp.WriteFile("outside.txt", Encoding.UTF8.GetBytes("outside"));
		Directory.CreateDirectory(Root);
		TempDirectory.CreateLinkOrSkip(Path.Combine(Root, $"20260101T000000Z-{id:N}-1.ndjson"), outside, directory: false);
		FileSessionTranscriptSink sink = NewSink();
		await using ISessionTranscript transcript = await sink.OpenAsync(Session(id: id), Ct);

		// Act
		Exception? thrown = await Record.ExceptionAsync(async () => await transcript.AppendAsync(Entry("through the link"), Ct));

		// Assert
		Assert.Null(thrown);
		Assert.Equal("outside", await File.ReadAllTextAsync(outside, Ct));
		Assert.Equal(9100, Assert.Single(_logger.Events).EventId);
	}

	/// <summary>
	/// Verifies that a directory configured as a link is the operator's choice and is used: the files land in its target and nowhere else.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WhenTheConfiguredDirectoryIsALink_WritesIntoItsTarget()
	{
		// Arrange
		string target = _temp.Combine("real");
		Directory.CreateDirectory(target);
		string link = _temp.Combine("alias");
		TempDirectory.CreateLinkOrSkip(link, target, directory: true);
		FileSessionTranscriptSink sink = NewSink(directory: link);

		// Act
		await using (ISessionTranscript transcript = await sink.OpenAsync(Session(), Ct))
		{
			await transcript.AppendAsync(Entry("hello"), Ct);
		}

		// Assert
		Assert.Single(Directory.GetFiles(target));
		Assert.DoesNotContain(_logger.Events, static e => e.Level >= LogLevel.Warning);
	}

	/// <summary>
	/// Verifies that on Unix a transcript is readable by its owner only, because it holds device output.
	/// </summary>
	[Fact]
	public async Task AppendAsync_OnUnix_CreatesTheFileForTheOwnerOnly()
	{
		// Arrange
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix file modes do not exist on Windows (the ACL of the directory applies).");
		FileSessionTranscriptSink sink = NewSink();

		// Act
		await using (ISessionTranscript transcript = await sink.OpenAsync(Session(), Ct))
		{
			await transcript.AppendAsync(Entry("x"), Ct);
		}

		// Assert
		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Assert.Single(Files())));
		}
	}

	/// <summary>
	/// Verifies that the log lines of the sink name the session and numbers only: the file created is a Debug line without a path, and no line carries the text of an entry.
	/// </summary>
	[Fact]
	public async Task Logs_NeverCarryAPathOrTheTextOfAnEntry()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink(4096, maxFiles: 1);
		Guid id = Guid.CreateVersion7();

		// Act
		await using (ISessionTranscript transcript = await sink.OpenAsync(Session(id: id), Ct))
		{
			for (int index = 0; index < 20; index++)
			{
				await transcript.AppendAsync(Entry("ENTRY-TEXT-" + new string('q', 400)), Ct);
			}
		}

		// Assert
		Assert.Equal([9102, 9101], _logger.Events.Select(static e => e.EventId));
		Assert.DoesNotContain("ENTRY-TEXT", _logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain(_temp.Path, _logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain(".ndjson", _logger.AllText, StringComparison.Ordinal);
		Assert.All(_logger.Events, e => Assert.Equal(id, e.State["SessionId"]));
	}

	/// <summary>
	/// Verifies that a logger that throws does not make the transcript fail.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WhenTheLoggerThrows_StillWrites()
	{
		// Arrange
		FileSessionTranscriptSink sink = new(new SessionTranscriptFileOptions { Directory = Root, MaxFileBytes = 4096, MaxFilesPerSession = 1 }, _time, new ThrowingLogger());

		// Act
		Exception? thrown = await Record.ExceptionAsync(async () =>
		{
			await using ISessionTranscript transcript = await sink.OpenAsync(Session(), Ct);
			for (int index = 0; index < 20; index++)
			{
				await transcript.AppendAsync(Entry(new string('q', 400)), Ct);
			}
		});

		// Assert
		Assert.Null(thrown);
		Assert.Single(Files());
	}

	/// <summary>
	/// Verifies the validation of the options: a directory that is not absolute and every limit outside its range are refused when the sink is created.
	/// </summary>
	[Fact]
	public void Constructor_WithInvalidOptions_Throws()
	{
		// Arrange, Act and Assert
		Assert.Throws<ArgumentNullException>(() => new FileSessionTranscriptSink(null!));
		Assert.Throws<ArgumentException>(() => new FileSessionTranscriptSink(new SessionTranscriptFileOptions { Directory = "relative/path" }));
		Assert.Throws<ArgumentException>(() => new FileSessionTranscriptSink(new SessionTranscriptFileOptions { Directory = " " }));
		Assert.Throws<ArgumentOutOfRangeException>(() => new FileSessionTranscriptSink(new SessionTranscriptFileOptions { Directory = Root, MaxFileBytes = 100 }));
		Assert.Throws<ArgumentOutOfRangeException>(() => new FileSessionTranscriptSink(new SessionTranscriptFileOptions { Directory = Root, MaxFileBytes = int.MaxValue }));
		Assert.Throws<ArgumentOutOfRangeException>(() => new FileSessionTranscriptSink(new SessionTranscriptFileOptions { Directory = Root, MaxFilesPerSession = 0 }));
		Assert.Throws<ArgumentOutOfRangeException>(() => new FileSessionTranscriptSink(new SessionTranscriptFileOptions { Directory = Root, MaxFilesPerSession = 65 }));
		Assert.Throws<ArgumentOutOfRangeException>(() => new FileSessionTranscriptSink(new SessionTranscriptFileOptions { Directory = Root, MaxEntryChars = 1 }));
	}

	/// <summary>
	/// Verifies the argument check of <see cref="FileSessionTranscriptSink.OpenAsync"/>.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithANullSession_Throws()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink();

		// Act and Assert
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await sink.OpenAsync(null!, Ct));
	}

	/// <summary>
	/// Verifies that a negative offset is stored as zero.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WithANegativeOffset_StoresZero()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink();

		// Act
		await using (ISessionTranscript transcript = await sink.OpenAsync(Session(), Ct))
		{
			await transcript.AppendAsync(new TranscriptEntry(TimeSpan.FromSeconds(-5), TranscriptDirection.Read, "x"), Ct);
		}

		// Assert
		using JsonDocument entry = JsonDocument.Parse(Lines(Assert.Single(Files()))[1]);
		Assert.Equal(0, entry.RootElement.GetProperty("t").GetDouble());
	}
}
