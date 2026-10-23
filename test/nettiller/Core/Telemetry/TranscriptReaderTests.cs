// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Files;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Tests of <see cref="TranscriptReader"/>, <see cref="SessionRecording"/> and <see cref="TranscriptStreamReader"/>: that the reader reads exactly what <see cref="FileSessionTranscriptSink"/> writes (one segment, many segments,
/// a cut entry, the size-limit marker), that it reads a hand-written transcript in the format of the documentation with either line end, and that it refuses everything else with a fixed message that never quotes the transcript.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TranscriptReaderTests : IDisposable
{
	private const string PLANTED = "PLANTED-TOKEN-4711";

	private static readonly Guid _id = Guid.ParseExact("0194a7c2d3e47f108a5b6c7d8e9f0a1b", "N");

	private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false);

	private readonly TempDirectory _temp = new();

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private string Root => _temp.Combine("transcripts");

	/// <summary>Gets the refusals: a name, the text of a transcript that holds the planted token, and the message the reader gives.</summary>
	public static TheoryData<string, string, string> Refusals
	{
		get
		{
			TheoryData<string, string, string> data = new();
			string header = HeaderLine(_id);

			// The header.
			Add(data, "an empty text", TranscriptNdjson.NO_HEADER_MESSAGE);
			Add(data, "a blank first line", TranscriptNdjson.NO_HEADER_MESSAGE, string.Empty, header);
			Add(data, "another schema", TranscriptNdjson.UNSUPPORTED_SCHEMA_MESSAGE, J($"{{'schema':'goldbull.nettiller.transcript/2-{PLANTED}','kind':'cli','deviceType':'linux','sessionId':'{_id:N}','segment':1}}"));
			Add(data, "another schema with other fields", TranscriptNdjson.UNSUPPORTED_SCHEMA_MESSAGE, J($"{{'schema':'other-{PLANTED}','extra':1}}"));
			Add(data, "a header without a schema", TranscriptNdjson.HEADER_INVALID_MESSAGE, J($"{{'kind':'cli','deviceType':'linux','sessionId':'{_id:N}','segment':1}}"));
			Add(data, "a header whose schema is a number", TranscriptNdjson.HEADER_INVALID_MESSAGE, J($"{{'schema':1,'kind':'cli','deviceType':'linux','sessionId':'{_id:N}','segment':1}}"));
			Add(data, "a header that is not JSON", TranscriptNdjson.HEADER_INVALID_MESSAGE, $"not json {PLANTED}");
			Add(data, "a header that is an array", TranscriptNdjson.HEADER_INVALID_MESSAGE, $"[1,\"{PLANTED}\"]");
			Add(data, "a header with an unknown field", TranscriptNdjson.UNKNOWN_FIELD_MESSAGE, J($"{{'schema':'{TranscriptReader.SCHEMA}','kind':'cli','deviceType':'linux','sessionId':'{_id:N}','segment':1,'{PLANTED}':1}}"));
			Add(data, "a header with a repeated key", TranscriptNdjson.HEADER_INVALID_MESSAGE, J($"{{'schema':'{TranscriptReader.SCHEMA}','kind':'cli','kind':'cli','deviceType':'linux','sessionId':'{_id:N}','segment':1}}"));
			Add(data, "a header with an unknown kind", TranscriptNdjson.HEADER_INVALID_MESSAGE, HeaderLine(_id, kind: PLANTED));
			Add(data, "a header with the kind value of a former release", TranscriptNdjson.HEADER_INVALID_MESSAGE, HeaderLine(_id, kind: "netconf"));
			Add(data, "a header with a session id that has dashes", TranscriptNdjson.HEADER_INVALID_MESSAGE, J($"{{'schema':'{TranscriptReader.SCHEMA}','kind':'cli','deviceType':'linux','sessionId':'{_id:D}','segment':1}}"));
			Add(data, "a header with a short session id", TranscriptNdjson.HEADER_INVALID_MESSAGE, HeaderLine(_id, sessionId: PLANTED));
			Add(data, "a header with segment zero", TranscriptNdjson.HEADER_INVALID_MESSAGE, HeaderLine(_id, segment: 0));
			Add(data, "a header with a segment that is text", TranscriptNdjson.HEADER_INVALID_MESSAGE, J($"{{'schema':'{TranscriptReader.SCHEMA}','kind':'cli','deviceType':'linux','sessionId':'{_id:N}','segment':'{PLANTED}'}}"));
			Add(data, "a header with an empty device type", TranscriptNdjson.HEADER_INVALID_MESSAGE, HeaderLine(_id, deviceType: string.Empty));
			Add(data, "a header without a device type", TranscriptNdjson.HEADER_INVALID_MESSAGE, J($"{{'schema':'{TranscriptReader.SCHEMA}','kind':'cli','sessionId':'{_id:N}','segment':1}}"));
			Add(data, "a header whose device type holds an unpaired surrogate escape", TranscriptNdjson.HEADER_INVALID_MESSAGE, J($"{{'schema':'{TranscriptReader.SCHEMA}','kind':'cli','deviceType':'{PLANTED}\\ud800','sessionId':'{_id:N}','segment':1}}"));
			Add(data, "a header whose session id holds an unpaired surrogate escape", TranscriptNdjson.HEADER_INVALID_MESSAGE, J($"{{'schema':'{TranscriptReader.SCHEMA}','kind':'cli','deviceType':'linux','sessionId':'{PLANTED}\\udc00','segment':1}}"));

			// The events.
			Add(data, "an entry with an unknown field", TranscriptNdjson.UNKNOWN_FIELD_MESSAGE, header, J($"{{'t':1,'d':'read','{PLANTED}':1}}"));
			Add(data, "a second header in the middle", TranscriptNdjson.UNKNOWN_FIELD_MESSAGE, header, header);
			Add(data, "an entry with an unknown direction", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, J($"{{'t':1,'d':'{PLANTED}'}}"));
			Add(data, "an entry with a negative offset", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, J($"{{'t':-1,'d':'read','x':'{PLANTED}'}}"));
			Add(data, "an entry whose offset is text", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, J($"{{'t':'{PLANTED}','d':'read'}}"));
			Add(data, "an entry with an offset beyond a time span", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, J($"{{'t':1e30,'d':'read','x':'{PLANTED}'}}"));
			Add(data, "an entry with an offset above the range of a time span", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, J($"{{'t':9.3e14,'d':'read','x':'{PLANTED}'}}"));
			Add(data, "an entry with an offset one millisecond above the largest time span", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, J($"{{'t':922337203685478,'d':'read','x':'{PLANTED}'}}"));
			Add(data, "an entry whose text ends in an unpaired high surrogate escape", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, J($"{{'t':1,'d':'read','x':'{PLANTED}\\ud800'}}"));
			Add(data, "an entry whose text is an unpaired low surrogate escape", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, J($"{{'t':1,'d':'read','x':'\\udc00{PLANTED}'}}"));
			Add(data, "an entry whose text is a number", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, J("{'t':1,'d':'read','x':5}"));
			Add(data, "an entry whose cut is not longer than its text", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, J($"{{'t':1,'d':'read','x':'{PLANTED}','cut':{PLANTED.Length}}}"));
			Add(data, "an entry whose cut is negative", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, J("{'t':1,'d':'read','cut':-5}"));
			Add(data, "an entry whose cut is text", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, J($"{{'t':1,'d':'read','cut':'{PLANTED}'}}"));
			Add(data, "an entry without an offset", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, J($"{{'d':'read','x':'{PLANTED}'}}"));
			Add(data, "an entry without a direction", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, J($"{{'t':1,'x':'{PLANTED}'}}"));
			Add(data, "an entry with a repeated key", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, J($"{{'t':1,'t':2,'d':'read','x':'{PLANTED}'}}"));
			Add(data, "an entry that is a number", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, "5");
			Add(data, "an entry that is a string", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, $"\"{PLANTED}\"");
			Add(data, "an entry that is cut off", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, J($"{{'t':1,'d':'read','x':'{PLANTED}"));
			Add(data, "an entry with text after it", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, J($"{{'t':1,'d':'read'}} {PLANTED}"));
			Add(data, "an entry with a trailing comma", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, J($"{{'t':1,'d':'read','x':'{PLANTED}',}}"));
			Add(data, "a line of white space", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, "   ");
			Add(data, "an end marker with another reason", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, J($"{{'end':'{PLANTED}'}}"));
			Add(data, "an end marker with other fields", TranscriptNdjson.ENTRY_INVALID_MESSAGE, header, J($"{{'end':'size-limit','t':1,'x':'{PLANTED}'}}"));
			Add(data, "an entry after the end marker", TranscriptNdjson.AFTER_END_MESSAGE, header, EndLine(), J($"{{'t':1,'d':'read','x':'{PLANTED}'}}"));
			Add(data, "a second end marker", TranscriptNdjson.AFTER_END_MESSAGE, header, EndLine(), EndLine());
			Add(data, "garbage after the end marker", TranscriptNdjson.AFTER_END_MESSAGE, header, EndLine(), PLANTED);
			Add(data, "a blank line between the lines", TranscriptNdjson.BLANK_LINE_MESSAGE, header, string.Empty, J($"{{'t':1,'d':'read','x':'{PLANTED}'}}"));
			return data;
		}
	}

	/// <summary>Gets the segment numbers of file sets that are not 1 to n: a gap, a repeat, and a first file that is not segment one.</summary>
	public static TheoryData<int[]> SegmentNumbersThatAreNotOneToN
	{
		get
		{
			TheoryData<int[]> data = new();
			data.Add([1, 3]);
			data.Add([1, 1]);
			data.Add([2, 3]);
			data.Add([2]);
			data.Add([1, 2, 4]);
			return data;
		}
	}

	/// <inheritdoc/>
	public void Dispose() => _temp.Dispose();

	private static string J(string text) => text.Replace('\'', '"');

	private static string HeaderLine(Guid id, int segment = 1, string kind = "cli", string deviceType = "linux", string? sessionId = null) =>
		J($"{{'schema':'{TranscriptReader.SCHEMA}','kind':'{kind}','deviceType':'{deviceType}','sessionId':'{sessionId ?? id.ToString("N")}','segment':{segment}}}");

	private static string EndLine() => J("{'end':'size-limit'}");

	private static string ReadLine(string text) => J($"{{'t':1,'d':'read','x':'{text}'}}");

	private static void Add(TheoryData<string, string, string> data, string name, string message, params ReadOnlySpan<string> lines) =>
		data.Add(name, lines.Length == 0 ? string.Empty : string.Join('\n', lines) + "\n", message);

	private static string Lines(string lineEnd, params ReadOnlySpan<string> lines) => string.Join(lineEnd, lines) + lineEnd;

	private static StringReader Reader(string text) => new(text);

	private FileSessionTranscriptSink NewSink(int maxFileBytes = SessionTranscriptFileOptions.DEFAULT_MAX_FILE_BYTES, int maxFiles = SessionTranscriptFileOptions.DEFAULT_MAX_FILES_PER_SESSION, int maxEntryChars = SessionTranscriptFileOptions.DEFAULT_MAX_ENTRY_CHARS) =>
		new(new SessionTranscriptFileOptions { Directory = Root, MaxFileBytes = maxFileBytes, MaxFilesPerSession = maxFiles, MaxEntryChars = maxEntryChars }, _time);

	private static TranscriptSessionInfo NewSession(string deviceType = "linux", TranscriptKind kind = TranscriptKind.Cli) =>
		new() { SessionId = Guid.CreateVersion7(), DeviceType = deviceType, Kind = kind };

	private static async Task WriteAsync(FileSessionTranscriptSink sink, TranscriptSessionInfo session, IEnumerable<TranscriptEntry> entries)
	{
		await using ISessionTranscript transcript = await sink.OpenAsync(session, Ct);
		foreach (TranscriptEntry entry in entries)
		{
			await transcript.AppendAsync(entry, Ct);
		}
	}

	private string[] Files() => Directory.Exists(Root) ? [.. Directory.GetFiles(Root).Order(StringComparer.Ordinal)] : [];

	private static int SegmentOfName(string path)
	{
		string name = Path.GetFileNameWithoutExtension(path);
		return int.Parse(name[(name.LastIndexOf('-') + 1)..], CultureInfo.InvariantCulture);
	}

	private string WriteFile(string name, string text) => _temp.WriteFile(Path.Combine("transcripts", name), _utf8.GetBytes(text));

	private static string FileName(Guid id, int number) => $"20260101T000000Z-{id:N}-{number}.ndjson";

	private static async Task<InvalidDataException> RefusedAsync(Func<Task> read)
	{
		InvalidDataException refusal = await Assert.ThrowsAsync<InvalidDataException>(read);
		Assert.Null(refusal.InnerException);
		Assert.DoesNotContain(PLANTED, refusal.ToString(), StringComparison.Ordinal);
		return refusal;
	}

	/// <summary>Verifies the reader against the format as the documentation states it, with a hand-written transcript that no writer of this assembly produced: every field, every direction, a cut and the end marker.</summary>
	/// <param name="lineEnd">The line end of the text.</param>
	[Theory]
	[InlineData("\n")]
	[InlineData("\r\n")]
	public async Task ReadAsync_WithAHandWrittenTranscript_ReadsEveryFieldWithEitherLineEnd(string lineEnd)
	{
		// Arrange
		string text = Lines(
			lineEnd,
			J($"{{'schema':'goldbull.nettiller.transcript/1','kind':'cli','deviceType':'linux','sessionId':'{_id:N}','segment':1}}"),
			J("{'t':0.25,'d':'write','x':'show version\\r\\n'}"),
			J("{'t':12.346,'d':'read','x':'Version 1.2.3 \\\"quoted\\\"\\r\\nrouter# '}"),
			J("{'t':13,'d':'read','x':'aaaa','cut':250}"),
			J("{'t':2000,'d':'error','x':'DeviceBusyException'}"),
			J("{'t':2000.5,'d':'close'}"),
			J("{'end':'size-limit'}"));

		// Act
		SessionRecording recording = await TranscriptReader.ReadAsync(Reader(text), Ct);

		// Assert
		Assert.Equal(new TranscriptSessionInfo { SessionId = _id, DeviceType = "linux", Kind = TranscriptKind.Cli }, recording.Session);
		TranscriptEntry[] expected =
		[
			new(TimeSpan.FromTicks(2_500), TranscriptDirection.Write, "show version\r\n"),
			new(TimeSpan.FromTicks(123_460), TranscriptDirection.Read, "Version 1.2.3 \"quoted\"\r\nrouter# "),
			new(TimeSpan.FromMilliseconds(13), TranscriptDirection.Read, "aaaa") { OriginalLength = 250 },
			new(TimeSpan.FromSeconds(2), TranscriptDirection.Error, "DeviceBusyException"),
			new(TimeSpan.FromTicks(20_005_000), TranscriptDirection.Close, null),
		];
		Assert.Equal(expected, recording.Entries);
		Assert.True(recording.IsTruncated);
		Assert.Equal(1, recording.SegmentCount);
	}

	/// <summary>Verifies that a file that was converted to the other line end by a checkout, or that mixes both, reads the same.</summary>
	[Fact]
	public async Task ReadAsync_WithMixedLineEnds_ReadsEveryLine()
	{
		// Arrange
		string text = HeaderLine(_id) + "\r\n" + J("{'t':1,'d':'read','x':'one'}") + "\n" + J("{'t':2,'d':'read','x':'two'}") + "\r\n" + J("{'t':3,'d':'read','x':'three'}") + "\n";

		// Act
		SessionRecording recording = await TranscriptReader.ReadAsync(Reader(text), Ct);

		// Assert
		Assert.Equal(["one", "two", "three"], recording.Entries.Select(static entry => entry.Text));
		Assert.False(recording.IsTruncated);
	}

	/// <summary>Verifies the edges of a file: no line end after the last line, blank lines at the end, a byte order mark, and a header only.</summary>
	[Fact]
	public async Task ReadAsync_WithTheEdgesOfAFile_ReadsThem()
	{
		// Arrange
		string header = HeaderLine(_id);
		string entry = J("{'t':1,'d':'read','x':'one'}");

		// Act
		SessionRecording withoutFinalLineEnd = await TranscriptReader.ReadAsync(Reader(header + "\n" + entry), Ct);
		SessionRecording withBlankLinesAtTheEnd = await TranscriptReader.ReadAsync(Reader(header + "\r\n" + entry + "\r\n\r\n\n"), Ct);
		SessionRecording withByteOrderMark = await TranscriptReader.ReadAsync(Reader("\uFEFF" + header + "\n" + entry + "\n"), Ct);
		SessionRecording headerOnly = await TranscriptReader.ReadAsync(Reader(header + "\n"), Ct);

		// Assert
		Assert.Equal("one", Assert.Single(withoutFinalLineEnd.Entries).Text);
		Assert.Equal("one", Assert.Single(withBlankLinesAtTheEnd.Entries).Text);
		Assert.Equal("one", Assert.Single(withByteOrderMark.Entries).Text);
		Assert.Empty(headerOnly.Entries);
		Assert.Equal(_id, headerOnly.Session.SessionId);
	}

	/// <summary>Verifies that the largest offset a time span holds, in whole milliseconds, is read to the tick: the bound that refuses larger offsets does not refuse it.</summary>
	[Fact]
	public async Task ReadAsync_WithTheLargestWholeMillisecondOffset_ReadsItToTheTick()
	{
		// Arrange
		string text = Lines("\n", HeaderLine(_id), J("{'t':922337203685477,'d':'read','x':'late'}"));

		// Act
		SessionRecording recording = await TranscriptReader.ReadAsync(Reader(text), Ct);

		// Assert
		Assert.Equal(TimeSpan.FromTicks(9_223_372_036_854_770_000L), Assert.Single(recording.Entries).Offset);
	}

	/// <summary>Verifies that a header with the request-and-reply kind reads as that kind and that the device type of the header is returned as it is.</summary>
	[Fact]
	public async Task ReadAsync_WithAnRpcHeader_ReturnsTheKind()
	{
		// Arrange
		string text = HeaderLine(_id, kind: "rpc", deviceType: "junos") + "\n";

		// Act
		SessionRecording recording = await TranscriptReader.ReadAsync(Reader(text), Ct);

		// Assert
		Assert.Equal(TranscriptKind.Rpc, recording.Session.Kind);
		Assert.Equal("junos", recording.Session.DeviceType);
	}

	/// <summary>Verifies that the sink writes the header value of the request-and-reply kind, as a literal, and that the reader returns that kind for what the sink wrote.</summary>
	[Fact]
	public async Task ReadSessionAsync_AfterTheSinkWroteAnRpcSession_ReturnsTheKindFromTheHeaderValueRpc()
	{
		// Arrange
		FileSessionTranscriptSink sink = NewSink();
		TranscriptSessionInfo session = NewSession(kind: TranscriptKind.Rpc);
		await WriteAsync(sink, session, [new(TimeSpan.FromMilliseconds(1), TranscriptDirection.Write, "ping")]);
		string[] lines = await File.ReadAllLinesAsync(Assert.Single(Files()), Ct);

		// Act
		SessionRecording recording = await TranscriptReader.ReadSessionAsync(Root, session.SessionId, Ct);

		// Assert
		Assert.Equal($"{{\"schema\":\"goldbull.nettiller.transcript/1\",\"kind\":\"rpc\",\"deviceType\":\"linux\",\"sessionId\":\"{session.SessionId:N}\",\"segment\":1}}", lines[0]);
		Assert.Equal(session, recording.Session);
		Assert.Equal("ping", Assert.Single(recording.Entries).Text);
	}

	/// <summary>Verifies that the text of a line may be longer than the buffer of the reader, up to the size of the largest entry the sink writes.</summary>
	[Fact]
	public async Task ReadAsync_WithALongEntry_ReadsItWhole()
	{
		// Arrange
		string text = new('q', 2_000_000);
		string content = HeaderLine(_id) + "\n" + J($"{{'t':1,'d':'read','x':'{text}'}}") + "\n";

		// Act
		SessionRecording recording = await TranscriptReader.ReadAsync(Reader(content), Ct);

		// Assert
		Assert.Equal(text, Assert.Single(recording.Entries).Text);
	}

	/// <summary>Verifies that a line longer than the bound is refused before it is held in memory, with the fixed message.</summary>
	[Fact]
	public async Task ReadAsync_WithALineLongerThanTheBound_IsRefused()
	{
		// Arrange
		string content = HeaderLine(_id) + "\n" + new string('a', TranscriptNdjson.MAX_LINE_CHARS + 1) + "\n";

		// Act
		InvalidDataException refusal = await RefusedAsync(async () => await TranscriptReader.ReadAsync(Reader(content), Ct));

		// Assert
		Assert.Equal(TranscriptNdjson.LINE_TOO_LONG_MESSAGE, refusal.Message);
	}

	/// <summary>Verifies every refusal: the exception is an <see cref="InvalidDataException"/> with the fixed message of the rule, no inner exception, and nothing of the transcript in its text.</summary>
	/// <param name="name">What is wrong with the text.</param>
	/// <param name="text">The text.</param>
	/// <param name="message">The fixed message.</param>
	[Theory]
	[MemberData(nameof(Refusals))]
	public async Task ReadAsync_WithATranscriptThatBreaksTheFormat_IsRefusedWithAFixedMessage(string name, string text, string message)
	{
		// Arrange
		Assert.NotEmpty(name);

		// Act
		InvalidDataException refusal = await RefusedAsync(async () => await TranscriptReader.ReadAsync(Reader(text), Ct));

		// Assert
		Assert.Equal(message, refusal.Message);
	}

	/// <summary>Verifies that the reader does not dispose a text reader it was only given: the caller owns it.</summary>
	[Fact]
	public async Task ReadAsync_DoesNotDisposeTheReaderItWasGiven()
	{
		// Arrange
		using StringReader reader = Reader(HeaderLine(_id) + "\n");

		// Act
		_ = await TranscriptReader.ReadAsync(reader, Ct);

		// Assert
		Assert.Equal(string.Empty, await reader.ReadToEndAsync(Ct));
	}

	/// <summary>Verifies the argument checks of the three reading methods.</summary>
	[Fact]
	public async Task Read_WithInvalidArguments_Throws()
	{
		// Arrange, Act and Assert
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await TranscriptReader.ReadAsync(null!, Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await TranscriptReader.ReadFilesAsync(null!, Ct));
		await Assert.ThrowsAsync<ArgumentException>(async () => await TranscriptReader.ReadFilesAsync([], Ct));
		await Assert.ThrowsAsync<ArgumentException>(async () => await TranscriptReader.ReadFilesAsync([" "], Ct));
		await Assert.ThrowsAsync<ArgumentException>(async () => await TranscriptReader.ReadSessionAsync(" ", _id, Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await TranscriptStreamReader.OpenAsync(null!, Ct));
	}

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

	/// <summary>Verifies that a file written as bytes, with the line ends and the byte order mark a tool may add, reads through the file methods.</summary>
	[Fact]
	public async Task ReadFilesAsync_WithAFileThatStartsWithAByteOrderMark_ReadsIt()
	{
		// Arrange
		byte[] content = [.. Encoding.UTF8.GetPreamble(), .. _utf8.GetBytes(Lines("\r\n", HeaderLine(_id), J("{'t':1,'d':'read','x':'one'}")))];
		string path = _temp.WriteFile("bom.ndjson", content);

		// Act
		SessionRecording recording = await TranscriptReader.ReadFilesAsync([path], Ct);

		// Assert
		Assert.Equal("one", Assert.Single(recording.Entries).Text);
	}

	/// <summary>Verifies that bytes that are not UTF-8 are refused with the fixed message and without the bytes.</summary>
	[Fact]
	public async Task ReadFilesAsync_WithBytesThatAreNotUtf8_IsRefused()
	{
		// Arrange
		byte[] content = [.. _utf8.GetBytes(Lines("\n", HeaderLine(_id)) + J("{'t':1,'d':'read','x':'" + PLANTED)), 0xFF, 0xFE, .. _utf8.GetBytes(J("'}") + "\n")];
		string path = _temp.WriteFile("binary.ndjson", content);

		// Act
		InvalidDataException refusal = await RefusedAsync(async () => await TranscriptReader.ReadFilesAsync([path], Ct));

		// Assert
		Assert.Equal(TranscriptNdjson.ENCODING_INVALID_MESSAGE, refusal.Message);
	}

	/// <summary>Verifies that files of different sessions, kinds or device types are refused: the headers must agree.</summary>
	/// <param name="secondHeaderIsAnotherSession">Whether the second file names another session.</param>
	/// <param name="secondDeviceType">The device type of the second file.</param>
	/// <param name="secondKind">The kind of the second file.</param>
	[Theory]
	[InlineData(true, "linux", "cli")]
	[InlineData(false, "junos", "cli")]
	[InlineData(false, "linux", "rpc")]
	public async Task ReadFilesAsync_WithHeadersThatDisagree_IsRefused(bool secondHeaderIsAnotherSession, string secondDeviceType, string secondKind)
	{
		// Arrange
		string first = WriteFile("a-1.ndjson", Lines("\n", HeaderLine(_id, segment: 1), J("{'t':1,'d':'read','x':'one'}")));
		string second = WriteFile("a-2.ndjson", Lines("\n", HeaderLine(secondHeaderIsAnotherSession ? Guid.CreateVersion7() : _id, segment: 2, kind: secondKind, deviceType: secondDeviceType), J("{'t':2,'d':'read','x':'two'}")));

		// Act
		InvalidDataException refusal = await RefusedAsync(async () => await TranscriptReader.ReadFilesAsync([first, second], Ct));

		// Assert
		Assert.Equal(TranscriptNdjson.SESSION_MISMATCH_MESSAGE, refusal.Message);
	}

	/// <summary>Verifies that segment numbers other than 1 to n are refused: a gap, a repeat, and a first file that is not segment one.</summary>
	/// <param name="segments">The segment numbers of the files.</param>
	[Theory]
	[MemberData(nameof(SegmentNumbersThatAreNotOneToN))]
	public async Task ReadFilesAsync_WithSegmentsThatAreNotOneToN_IsRefused(int[] segments)
	{
		// Arrange
		string[] paths =
		[
			.. segments.Select((segment, index) => WriteFile($"b-{index}.ndjson", Lines("\n", HeaderLine(_id, segment: segment), J("{'t':1,'d':'read','x':'x'}")))),
		];

		// Act
		InvalidDataException refusal = await RefusedAsync(async () => await TranscriptReader.ReadFilesAsync(paths, Ct));

		// Assert
		Assert.Equal(TranscriptNdjson.SEGMENT_GAP_MESSAGE, refusal.Message);
	}

	/// <summary>Verifies that the end marker is allowed in the last segment only: a file that ends with it and is followed by another one is refused.</summary>
	[Fact]
	public async Task ReadFilesAsync_WithAnEndMarkerBeforeTheLastSegment_IsRefused()
	{
		// Arrange
		string first = WriteFile("c-1.ndjson", Lines("\n", HeaderLine(_id, segment: 1), J("{'t':1,'d':'read','x':'one'}"), EndLine()));
		string second = WriteFile("c-2.ndjson", Lines("\n", HeaderLine(_id, segment: 2), J("{'t':2,'d':'read','x':'two'}")));

		// Act
		InvalidDataException refusal = await RefusedAsync(async () => await TranscriptReader.ReadFilesAsync([second, first], Ct));

		// Assert
		Assert.Equal(TranscriptNdjson.AFTER_END_MESSAGE, refusal.Message);
	}

	/// <summary>Verifies that a file that does not follow the format is refused when it is given with others, and that a file may not be given twice.</summary>
	[Fact]
	public async Task ReadFilesAsync_WithABrokenFileAmongOthers_IsRefused()
	{
		// Arrange
		string good = WriteFile("d-1.ndjson", Lines("\n", HeaderLine(_id, segment: 1), J("{'t':1,'d':'read','x':'one'}")));
		string broken = WriteFile("d-2.ndjson", Lines("\n", HeaderLine(_id, segment: 2), J($"{{'t':2,'d':'read','x':'{PLANTED}','extra':true}}")));

		// Act
		InvalidDataException broke = await RefusedAsync(async () => await TranscriptReader.ReadFilesAsync([good, broken], Ct));
		InvalidDataException twice = await RefusedAsync(async () => await TranscriptReader.ReadFilesAsync([good, good], Ct));

		// Assert
		Assert.Equal(TranscriptNdjson.UNKNOWN_FIELD_MESSAGE, broke.Message);
		Assert.Equal(TranscriptNdjson.SEGMENT_GAP_MESSAGE, twice.Message);
	}

	/// <summary>Verifies that a canceled token stops every reading method with an <see cref="OperationCanceledException"/>.</summary>
	[Fact]
	public async Task Read_WithACanceledToken_Throws()
	{
		// Arrange
		string path = WriteFile(FileName(_id, 1), Lines("\n", HeaderLine(_id), J("{'t':1,'d':'read','x':'x'}")));
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync();

		// Act and Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await TranscriptReader.ReadAsync(Reader(Lines("\n", HeaderLine(_id))), canceled.Token));
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await TranscriptReader.ReadFilesAsync([path], canceled.Token));
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await TranscriptReader.ReadSessionAsync(Root, _id, canceled.Token));
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await TranscriptStreamReader.OpenAsync(Reader(Lines("\n", HeaderLine(_id))), canceled.Token));
	}

	/// <summary>Verifies that a cancel between two entries stops the enumeration of the stream reader at the next line.</summary>
	[Fact]
	public async Task ReadEntriesAsync_WhenCanceledBetweenEntries_StopsAtTheNextLine()
	{
		// Arrange
		using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		string text = Lines("\n", HeaderLine(_id), J("{'t':1,'d':'read','x':'one'}"), J("{'t':2,'d':'read','x':'two'}"), J("{'t':3,'d':'read','x':'three'}"));
		await using TranscriptStreamReader reader = await TranscriptStreamReader.OpenAsync(Reader(text), source.Token);
		List<TranscriptEntry> seen = [];

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
		{
			await foreach (TranscriptEntry entry in reader.ReadEntriesAsync(source.Token).ConfigureAwait(false))
			{
				seen.Add(entry);
				await source.CancelAsync();
			}
		});

		// Assert
		Assert.Equal("one", Assert.Single(seen).Text);
	}

	/// <summary>Verifies that the stream reader yields the same session, the same entries and the same truncation as the materialized reader over the same text, and that disposing it disposes the text reader.</summary>
	[Fact]
	public async Task TranscriptStreamReader_OverTheSameText_YieldsWhatReadAsyncReturns()
	{
		// Arrange
		string text = Lines(
			"\r\n",
			HeaderLine(_id, kind: "rpc", deviceType: "junos"),
			J("{'t':1.5,'d':'write','x':'get-config'}"),
			J("{'t':2.25,'d':'read','x':'<rpc-reply/>','cut':900}"),
			J("{'t':3,'d':'close'}"),
			EndLine());
		SessionRecording whole = await TranscriptReader.ReadAsync(Reader(text), Ct);
		StringReader source = Reader(text);
		List<TranscriptEntry> streamed = [];

		// Act
		TranscriptStreamReader reader = await TranscriptStreamReader.OpenAsync(source, Ct);
		bool truncatedBefore = reader.IsTruncated;
		await foreach (TranscriptEntry entry in reader.ReadEntriesAsync(Ct).ConfigureAwait(false))
		{
			streamed.Add(entry);
		}

		bool truncatedAfter = reader.IsTruncated;
		await reader.DisposeAsync();
		await reader.DisposeAsync();

		// Assert
		Assert.Equal(whole.Session, reader.Session);
		Assert.Equal(whole.Entries, streamed);
		Assert.Equal(3, streamed.Count);
		Assert.False(truncatedBefore);
		Assert.True(truncatedAfter);
		Assert.Equal(whole.IsTruncated, truncatedAfter);
		Assert.Throws<ObjectDisposedException>(() => source.ReadLine());
	}

	/// <summary>Verifies that a header that is refused disposes the text reader, because ownership passed to the call.</summary>
	[Fact]
	public async Task TranscriptStreamReader_OpenAsyncWithARefusedHeader_DisposesTheReader()
	{
		// Arrange
		StringReader source = Reader("not a header\n");

		// Act
		await Assert.ThrowsAsync<InvalidDataException>(async () => await TranscriptStreamReader.OpenAsync(source, Ct));

		// Assert
		Assert.Throws<ObjectDisposedException>(() => source.ReadLine());
	}

	/// <summary>Verifies that a canceled token passed to the opening call disposes the text reader the call took over.</summary>
	[Fact]
	public async Task TranscriptStreamReader_OpenAsyncWithACanceledToken_DisposesTheReader()
	{
		// Arrange
		StringReader source = Reader(Lines("\n", HeaderLine(_id)));
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync();

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await TranscriptStreamReader.OpenAsync(source, canceled.Token));

		// Assert
		Assert.Throws<ObjectDisposedException>(() => source.ReadLine());
	}

	/// <summary>Verifies that the entries cannot be read once the reader is disposed, whether or not the text reader under it objects (a plain text reader keeps answering after its disposal).</summary>
	[Fact]
	public async Task TranscriptStreamReader_ReadEntriesAsyncAfterDisposal_Throws()
	{
		// Arrange
		await using TranscriptStreamReader reader = await TranscriptStreamReader.OpenAsync(new PlainReader(Lines("\n", HeaderLine(_id), J("{'t':1,'d':'read','x':'one'}"))), Ct);
		await reader.DisposeAsync();

		// Act and Assert
		await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
		{
			await foreach (TranscriptEntry entry in reader.ReadEntriesAsync(Ct).ConfigureAwait(false))
			{
				Assert.NotNull(entry.Text);
			}
		});
	}

	/// <summary>Verifies that the entries are read once.</summary>
	[Fact]
	public async Task TranscriptStreamReader_ReadEntriesAsync_CanBeEnumeratedOnce()
	{
		// Arrange
		await using TranscriptStreamReader reader = await TranscriptStreamReader.OpenAsync(Reader(Lines("\n", HeaderLine(_id), J("{'t':1,'d':'read','x':'one'}"))), Ct);
		await foreach (TranscriptEntry entry in reader.ReadEntriesAsync(Ct).ConfigureAwait(false))
		{
			Assert.Equal("one", entry.Text);
		}

		// Act and Assert
		await Assert.ThrowsAsync<InvalidOperationException>(async () =>
		{
			await foreach (TranscriptEntry entry in reader.ReadEntriesAsync(Ct).ConfigureAwait(false))
			{
				Assert.NotNull(entry.Text);
			}
		});
	}

	/// <summary>Verifies that the stream reader refuses what the materialized reader refuses, when the enumeration reaches it, after the entries before it were yielded.</summary>
	[Fact]
	public async Task TranscriptStreamReader_WithABrokenLineLate_YieldsTheEntriesBeforeItThenIsRefused()
	{
		// Arrange
		string text = Lines("\n", HeaderLine(_id), J("{'t':1,'d':'read','x':'one'}"), J($"{{'t':2,'d':'read','x':'{PLANTED}','extra':1}}"));
		await using TranscriptStreamReader reader = await TranscriptStreamReader.OpenAsync(Reader(text), Ct);
		List<TranscriptEntry> seen = [];

		// Act
		InvalidDataException refusal = await RefusedAsync(async () =>
		{
			await foreach (TranscriptEntry entry in reader.ReadEntriesAsync(Ct).ConfigureAwait(false))
			{
				seen.Add(entry);
			}
		});

		// Assert
		Assert.Equal(TranscriptNdjson.UNKNOWN_FIELD_MESSAGE, refusal.Message);
		Assert.Equal("one", Assert.Single(seen).Text);
	}

	/// <summary>Verifies that the original length is part of the equality of an entry, so that a cut entry is not equal to the whole entry with the same text.</summary>
	[Fact]
	public void TranscriptEntry_OriginalLength_IsPartOfTheEquality()
	{
		// Arrange
		TranscriptEntry whole = new(TimeSpan.FromSeconds(1), TranscriptDirection.Read, "text");
		TranscriptEntry cut = whole with { OriginalLength = 10 };

		// Act and Assert
		Assert.Null(whole.OriginalLength);
		Assert.NotEqual(whole, cut);
		Assert.Equal(cut, new TranscriptEntry(TimeSpan.FromSeconds(1), TranscriptDirection.Read, "text") { OriginalLength = 10 });
	}

	/// <summary>A text reader that serves a text and nothing else: unlike <see cref="StringReader"/> it does not fail after it is disposed.</summary>
	/// <param name="text">The text.</param>
	private sealed class PlainReader(string text) : TextReader
	{
		private int _position;

		public override int Read(Span<char> buffer)
		{
			int count = Math.Min(buffer.Length, text.Length - _position);
			text.AsSpan(_position, count).CopyTo(buffer);
			_position += count;
			return count;
		}
	}
}
