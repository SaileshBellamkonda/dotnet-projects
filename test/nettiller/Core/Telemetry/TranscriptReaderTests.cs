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
public sealed partial class TranscriptReaderTests : IDisposable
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
