// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental members of the transcript

using GoldBull.NetTiller.Core.Files;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Tests of the two schema revisions of a transcript: the bytes of <c>/1</c>, which a command-line session is still written in, the round trip of a session of typed messages in <c>/2</c> with its correlation and operation name,
/// and which combinations of schema, kind and event fields the reader accepts.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TranscriptSchemaV2Tests : IDisposable
{
	private const string PLANTED = "PLANTED-TOKEN-4711";

	private const string ID = "0194a7c2d3e47f108a5b6c7d8e9f0a1b";

	private static readonly Guid _id = Guid.ParseExact(ID, "N");

	private readonly TempDirectory _temp = new();

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private string Root => _temp.Combine("transcripts");

	/// <inheritdoc/>
	public void Dispose() => _temp.Dispose();

	private static string J(string text) => text.Replace('\'', '"');

	private static string Header(int schema, string kind) =>
		J($"{{'schema':'goldbull.nettiller.transcript/{schema}','kind':'{kind}','deviceType':'linux','sessionId':'{ID}','segment':1}}");

	private static TranscriptSessionInfo Session(TranscriptKind kind) => new() { SessionId = _id, DeviceType = "linux", Kind = kind };

	private static TranscriptEntry Entry(string? text, string? correlation = null, string? operation = null) =>
		new(TimeSpan.FromMilliseconds(5), TranscriptDirection.Write, text) { Correlation = correlation, Operation = operation };

	private async Task<string[]> WriteAsync(TranscriptKind kind, int maxFileBytes, int maxEntryChars, params TranscriptEntry[] entries)
	{
		FileSessionTranscriptSink sink = new(new SessionTranscriptFileOptions { Directory = Root, MaxFileBytes = maxFileBytes, MaxFilesPerSession = 8, MaxEntryChars = maxEntryChars }, _time);
		await using (ISessionTranscript transcript = await sink.OpenAsync(Session(kind), Ct))
		{
			foreach (TranscriptEntry entry in entries)
			{
				await transcript.AppendAsync(entry, Ct);
			}
		}

		return [.. Directory.GetFiles(Root).Order(StringComparer.Ordinal)];
	}

	private static ValueTask<SessionRecording> ReadAsync(params string[] lines) => TranscriptReader.ReadAsync(new StringReader(string.Join('\n', lines) + "\n"), Ct);

	/// <summary>
	/// Pins the bytes that a command-line session is written in. The entry members of typed messages do not reach the file.
	/// </summary>
	[Fact]
	public async Task CliSession_IsWrittenAsSchema1_ByteForByte()
	{
		string file = Assert.Single(await WriteAsync(
			TranscriptKind.Cli,
			SessionTranscriptFileOptions.DEFAULT_MAX_FILE_BYTES,
			maxEntryChars: 16,
			new TranscriptEntry(TimeSpan.FromTicks(2_500), TranscriptDirection.Write, "show \u00e9\r\n") { Correlation = "7", Operation = "get" },
			new TranscriptEntry(TimeSpan.FromSeconds(1), TranscriptDirection.Read, new string('a', 20)),
			new TranscriptEntry(TimeSpan.FromSeconds(2), TranscriptDirection.Close, null)));

		string expected = string.Join(
			'\n',
			J($"{{'schema':'goldbull.nettiller.transcript/1','kind':'cli','deviceType':'linux','sessionId':'{ID}','segment':1}}"),
			J("{'t':0.25,'d':'write','x':'show \\u00E9\\r\\n'}"),
			J("{'t':1000,'d':'read','x':'aaaaaaaaaaaaaaaa','cut':20}"),
			J("{'t':2000,'d':'close'}")) + "\n";
		Assert.Equal(expected, await File.ReadAllTextAsync(file, Ct));
	}

	/// <summary>
	/// Verifies that a session of typed messages is written in schema 2 and read back with its correlation, operation name and cut.
	/// </summary>
	[Fact]
	public async Task RpcSession_RoundTripsWithCorrelationAndOperation()
	{
		string file = Assert.Single(await WriteAsync(
			TranscriptKind.Rpc,
			SessionTranscriptFileOptions.DEFAULT_MAX_FILE_BYTES,
			maxEntryChars: 16,
			Entry("<get/>", "101", "get-config"),
			Entry(new string('r', 40), "101"),
			Entry(text: null, operation: "commit")));

		Assert.StartsWith(Header(2, "rpc") + "\n", await File.ReadAllTextAsync(file, Ct), StringComparison.Ordinal);
		SessionRecording recording = await TranscriptReader.ReadFilesAsync([file], Ct);
		Assert.Equal(TranscriptKind.Rpc, recording.Session.Kind);
		Assert.Equal(
			[Entry("<get/>", "101", "get-config"), Entry(new string('r', 16), "101") with { OriginalLength = 40 }, Entry(text: null, operation: "commit")],
			recording.Entries);
	}

	/// <summary>
	/// Verifies the combinations of schema, kind and event fields that are read.
	/// </summary>
	[Theory]
	[InlineData(1, "cli", "")]
	[InlineData(2, "cli", "")]
	[InlineData(2, "rpc", "")]
	[InlineData(2, "rpc", ",'c':'1'")]
	[InlineData(2, "rpc", ",'o':'get'")]
	[InlineData(2, "rpc", ",'c':'1','o':'get'")]
	public async Task Matrix_Accepted(int schema, string kind, string fields)
	{
		SessionRecording recording = await ReadAsync(Header(schema, kind), J($"{{'t':1,'d':'read'{fields}}}"), J("{'end':'size-limit'}"));

		Assert.Single(recording.Entries);
	}

	/// <summary>
	/// Verifies that every other combination, and a correlation or an operation name outside its bounds, is refused with a fixed message.
	/// </summary>
	[Theory]
	[InlineData(1, "rpc", "", "header")]
	[InlineData(2, "netconf", "", "header")]
	[InlineData(3, "cli", "", "schema")]
	[InlineData(1, "cli", ",'c':'PLANTED-TOKEN-4711'", "field")]
	[InlineData(1, "cli", ",'o':'get'", "field")]
	[InlineData(2, "cli", ",'c':'1'", "field")]
	[InlineData(2, "cli", ",'o':'get'", "field")]
	[InlineData(2, "rpc", ",'z':'PLANTED-TOKEN-4711'", "field")]
	[InlineData(2, "rpc", ",'c':''", "entry")]
	[InlineData(2, "rpc", ",'c':5", "entry")]
	[InlineData(2, "rpc", ",'c':null", "entry")]
	[InlineData(2, "rpc", ",'c':'PLANTED-TOKEN-4711\\n'", "entry")]
	[InlineData(2, "rpc", ",'c':'\\u007f'", "entry")]
	[InlineData(2, "rpc", ",'c':'\\ud800'", "entry")]
	[InlineData(2, "rpc", ",'c':'1','c':'2'", "entry")]
	[InlineData(2, "rpc", ",'o':''", "entry")]
	[InlineData(2, "rpc", ",'o':'PLANTED-TOKEN-4711'", "entry")]
	[InlineData(2, "rpc", ",'o':5", "entry")]
	[InlineData(2, "rpc", ",'o':'get','o':'get'", "entry")]
	public async Task Matrix_Refused(int schema, string kind, string fields, string rule)
	{
		InvalidDataException refusal = await Assert.ThrowsAsync<InvalidDataException>(async () => await ReadAsync(Header(schema, kind), J($"{{'t':1,'d':'read'{fields}}}")));

		Assert.Equal(
			rule switch
			{
				"header" => TranscriptNdjson.HEADER_INVALID_MESSAGE,
				"schema" => TranscriptNdjson.UNSUPPORTED_SCHEMA_MESSAGE,
				"field" => TranscriptNdjson.UNKNOWN_FIELD_MESSAGE,
				_ => TranscriptNdjson.ENTRY_INVALID_MESSAGE,
			},
			refusal.Message);
		Assert.Null(refusal.InnerException);
	}

	/// <summary>
	/// Verifies the length bounds of the two fields, and that the end marker holds neither.
	/// </summary>
	[Fact]
	public async Task Bounds_OfTheFields_AreEnforced()
	{
		string Line(int correlation, int operation) => J($"{{'t':1,'d':'read','c':'{new string('c', correlation)}','o':'{new string('o', operation)}'}}");

		Assert.Single((await ReadAsync(Header(2, "rpc"), Line(128, 64))).Entries);
		_ = await Assert.ThrowsAsync<InvalidDataException>(async () => await ReadAsync(Header(2, "rpc"), Line(129, 1)));
		_ = await Assert.ThrowsAsync<InvalidDataException>(async () => await ReadAsync(Header(2, "rpc"), Line(1, 65)));
		_ = await Assert.ThrowsAsync<InvalidDataException>(async () => await ReadAsync(Header(2, "rpc"), J("{'end':'size-limit','c':'1'}")));
		_ = await Assert.ThrowsAsync<InvalidDataException>(async () => await ReadAsync(Header(2, "rpc"), J("{'end':'size-limit','o':'get'}")));
	}

	/// <summary>
	/// Verifies that the writer only writes values that the reader accepts: a correlation is cut to 128 characters and its control characters and unpaired surrogates are replaced, and a name outside the grammar is left out.
	/// </summary>
	[Fact]
	public async Task Writer_KeepsTheFieldsReadable()
	{
		string file = Assert.Single(await WriteAsync(
			TranscriptKind.Rpc,
			SessionTranscriptFileOptions.DEFAULT_MAX_FILE_BYTES,
			maxEntryChars: 100,
			Entry("a", "x\r\ny\u007f", "Not A Name"),
			Entry("b", new string('c', 127) + "\ud83d\ude00", "get"),
			Entry("c", "z\ud800", string.Empty),
			Entry("d", string.Empty)));

		SessionRecording recording = await TranscriptReader.ReadFilesAsync([file], Ct);

		Assert.Equal(
			[Entry("a", "x\ufffd\ufffdy\ufffd"), Entry("b", new string('c', 127), "get"), Entry("c", "z\ufffd"), Entry("d")],
			recording.Entries);
	}

	/// <summary>
	/// Verifies that the largest entry of typed messages still fits an empty file of the smallest size, and that every segment has the header of schema 2.
	/// </summary>
	[Fact]
	public async Task RpcSegments_FitTheFileAndRepeatTheHeader()
	{
		TranscriptEntry largest = Entry(new string('\u0001', 5000), new string('\u00e9', 128), new string('o', 64));

		string[] files = await WriteAsync(TranscriptKind.Rpc, maxFileBytes: 4096, maxEntryChars: 5000, largest, largest, largest);

		Assert.Equal(3, files.Length);
		Assert.All(files, static file => Assert.InRange(new FileInfo(file).Length, 1, 4096));
		SessionRecording recording = await TranscriptReader.ReadFilesAsync(files, Ct);
		Assert.Equal(3, recording.Entries.Count);
		Assert.All(recording.Entries, static entry => Assert.Equal(5000, entry.OriginalLength));
	}

	/// <summary>
	/// Verifies that the text sink puts the operation and the correlation in front of a message and ends it with a line break, and writes a command-line entry as it is.
	/// </summary>
	[Fact]
	public async Task TextSink_PrefixesTypedEntries()
	{
		StringWriter writer = new();
		await using (ISessionTranscript transcript = await new TextWriterSessionTranscriptSink(writer, disposeWriter: false).OpenAsync(Session(TranscriptKind.Rpc), Ct))
		{
			await transcript.AppendAsync(Entry("plain "), Ct);
			await transcript.AppendAsync(Entry("<a/>", "7", "get"), Ct);
			await transcript.AppendAsync(Entry("<b/>", operation: "get"), Ct);
			await transcript.AppendAsync(Entry("<c/>", "7\n8"), Ct);
		}

		Assert.Equal("plain [get 7] <a/>\n[get] <b/>\n[7\ufffd8] <c/>\n", writer.ToString());
	}

	/// <summary>
	/// Verifies the ids of the two revisions and the values of the kinds, which the files hold.
	/// </summary>
	[Fact]
	public void Schemas_AndKinds_ArePinned()
	{
		Assert.Equal("goldbull.nettiller.transcript/1", TranscriptReader.SCHEMA);
		Assert.Equal("goldbull.nettiller.transcript/2", TranscriptReader.SCHEMA_V2);
		Assert.Equal([TranscriptKind.Cli, TranscriptKind.Rpc], Enum.GetValues<TranscriptKind>());
		Assert.Equal(1, (int)TranscriptKind.Rpc);
		Assert.DoesNotContain(PLANTED, TranscriptReader.SCHEMA_V2, StringComparison.Ordinal);
	}
}
