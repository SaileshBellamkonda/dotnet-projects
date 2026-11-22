// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GoldBull.Apps.Cli.TextExtract.Harness;
using GoldBull.Apps.Cli.TextExtract.Lint;
using GoldBull.TextExtract;
using Message = byte[];

namespace GoldBull.Apps.Cli.TextExtract.LanguageServer;

/// <summary>
/// Tests of the <c>lsp</c> command, the language server: the sessions are served over streams in memory, with every expected
/// position, code and error number written out; the tests of the command line start the program as a process.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LanguageServerTests
{
	private const string TEMPLATE_URI = "file:///work/ports.textextract";

	private const string CATALOG_URI = "file:///work/index.textextract-catalog";

	// Not a template and not a catalog: reading it as the one or the other gives different codes.
	private const string BAD_CATALOG = "textextract-catalog 1\nbogus line\n";

	private const string ASTRAL = "textextract 1\nfield A `\U0001F600+` zzz\n";

	/// <summary>Gets the notifications whose parameters cannot be used, each with a label.</summary>
	public static TheoryData<string, string> UnusableNotifications =>
	new()
	{
		{ "no-params", """{"jsonrpc":"2.0","method":"textDocument/didOpen"}""" },
		{ "params-is-an-array", """{"jsonrpc":"2.0","method":"textDocument/didOpen","params":[]}""" },
		{ "no-document", """{"jsonrpc":"2.0","method":"textDocument/didOpen","params":{}}""" },
		{ "open-without-uri", """{"jsonrpc":"2.0","method":"textDocument/didOpen","params":{"textDocument":{"text":"x"}}}""" },
		{ "open-without-text", """{"jsonrpc":"2.0","method":"textDocument/didOpen","params":{"textDocument":{"uri":"file:///a"}}}""" },
		{ "text-is-a-number", """{"jsonrpc":"2.0","method":"textDocument/didOpen","params":{"textDocument":{"uri":"file:///a","text":7}}}""" },
		{ "text-is-half-a-pair", """{"jsonrpc":"2.0","method":"textDocument/didOpen","params":{"textDocument":{"uri":"file:///a","text":"\ud800"}}}""" },
		{ "version-is-a-string", """{"jsonrpc":"2.0","method":"textDocument/didOpen","params":{"textDocument":{"uri":"file:///a","version":"x","text":"x"}}}""" },
		{ "change-without-changes", """{"jsonrpc":"2.0","method":"textDocument/didChange","params":{"textDocument":{"uri":"file:///a"}}}""" },
		{ "change-with-no-change", """{"jsonrpc":"2.0","method":"textDocument/didChange","params":{"textDocument":{"uri":"file:///a"},"contentChanges":[]}}""" },
		{ "change-that-is-null", """{"jsonrpc":"2.0","method":"textDocument/didChange","params":{"textDocument":{"uri":"file:///a"},"contentChanges":[null]}}""" },
		{ "change-without-text", """{"jsonrpc":"2.0","method":"textDocument/didChange","params":{"textDocument":{"uri":"file:///a"},"contentChanges":[{}]}}""" },
		{ "change-without-uri", """{"jsonrpc":"2.0","method":"textDocument/didChange","params":{"textDocument":{},"contentChanges":[{"text":"x"}]}}""" },
		{ "close-without-uri", """{"jsonrpc":"2.0","method":"textDocument/didClose","params":{"textDocument":{}}}""" },
		{ "member-name-is-half-a-pair", """{"jsonrpc":"2.0","method":"textDocument/didOpen","params":{"textDocument":{"uri":"file:///a","te\ud800":"x"}}}""" },
		{ "document-name-is-half-a-pair", """{"jsonrpc":"2.0","method":"textDocument/didOpen","params":{"textDocument\ud800":{}}}""" },
	};

	/// <summary>Gets the messages that are no request and no notification, each with the identifier of its error.</summary>
	public static TheoryData<string, string, string> InvalidMessages =>
	new()
	{
		{ "array", "[1]", "null" },
		{ "string", "\"x\"", "null" },
		{ "no-method", """{"jsonrpc":"2.0","id":3}""", "3" },
		{ "older-version", """{"jsonrpc":"1.0","id":3,"method":"shutdown"}""", "3" },
		{ "no-version", """{"id":3,"method":"shutdown"}""", "3" },
		{ "version-is-a-number", """{"jsonrpc":2.0,"id":3,"method":"shutdown"}""", "3" },
		{ "id-is-an-object", """{"jsonrpc":"2.0","id":{},"method":"shutdown"}""", "null" },
		{ "id-is-null", """{"jsonrpc":"2.0","id":null,"method":"shutdown"}""", "null" },
		{ "id-is-half-a-pair", """{"jsonrpc":"2.0","id":"\ud800","method":"shutdown"}""", "null" },
		{ "method-is-a-number", """{"jsonrpc":"2.0","id":3,"method":7}""", "3" },
		{ "method-is-half-a-pair", """{"jsonrpc":"2.0","id":3,"method":"\ud800"}""", "3" },
		{ "exit-without-version", """{"method":"exit"}""", "null" },
		{ "member-name-is-half-a-pair", """{"jsonrpc":"2.0","id":3,"method":"shutdown","i\ud800":1}""", "null" },
		{ "parameters-name-is-half-a-pair", """{"jsonrpc":"2.0","method":"textDocument/didOpen","p\ud800arams":{}}""", "null" },
	};

	/// <summary>The answer to <c>initialize</c> says that the server wants the whole text of each opened document and names itself.</summary>
	[Fact]
	public void Initialize_Answers_WithFullTextSynchronization()
	{
		// Act
		(int exitCode, List<JsonElement> messages) = Serve(Request("1", "initialize"));

		// Assert
		JsonElement answer = Assert.Single(messages);
		Assert.Equal("2.0", answer.GetProperty("jsonrpc").GetString());
		Assert.Equal("1", answer.GetProperty("id").GetRawText());
		JsonElement result = answer.GetProperty("result");
		JsonElement synchronization = result.GetProperty("capabilities").GetProperty("textDocumentSync");
		Assert.True(synchronization.GetProperty("openClose").GetBoolean());
		Assert.Equal(1, synchronization.GetProperty("change").GetInt32());
		Assert.Single(result.GetProperty("capabilities").EnumerateObject());
		Assert.Equal("textextract", result.GetProperty("serverInfo").GetProperty("name").GetString());
		Assert.Equal(1, exitCode);
	}

	/// <summary><c>shutdown</c> answers with a null result under the identifier it was asked with, and <c>exit</c> then ends with 0.</summary>
	[Fact]
	public void Exit_AfterShutdown_ExitsZeroAndShutdownAnswersNull()
	{
		// Act
		(int exitCode, List<JsonElement> messages) = Serve(Request("1", "initialize"), Notification("initialized"), Request("\"last\"", "shutdown"), Notification("exit"), Request("9", "shutdown"));

		// Assert
		Assert.Equal(0, exitCode);
		Assert.Equal(2, messages.Count);
		Assert.Equal("\"last\"", messages[1].GetProperty("id").GetRawText());
		Assert.Equal(JsonValueKind.Null, messages[1].GetProperty("result").ValueKind);
		Assert.False(messages[1].TryGetProperty("error", out _));
	}

	/// <summary>A session that ends without <c>shutdown</c> and <c>exit</c> in that order ends with 1.</summary>
	/// <param name="label">What the client sends.</param>
	[Theory]
	[InlineData("nothing")]
	[InlineData("exit-first")]
	[InlineData("exit-without-shutdown")]
	[InlineData("end-without-exit")]
	[InlineData("end-after-shutdown")]
	public void Session_NotEndedByShutdownThenExit_ExitsOne(string label)
	{
		// Arrange
		byte[][] frames = label switch
		{
			"nothing" => [],
			"exit-first" => [Notification("exit")],
			"exit-without-shutdown" => [Request("1", "initialize"), Notification("exit")],
			"end-without-exit" => [Request("1", "initialize")],
			_ => [Request("1", "initialize"), Request("2", "shutdown")],
		};

		// Act
		(int exitCode, _) = Serve(frames);

		// Assert
		Assert.Equal(1, exitCode);
	}

	/// <summary>Before <c>initialize</c> a request is refused with -32002 and a notification is dropped.</summary>
	[Fact]
	public void Request_BeforeInitialize_IsRefusedAndNotificationsAreDropped()
	{
		// Act
		(_, List<JsonElement> messages) = Serve(Request("7", "shutdown"), DidOpen(TEMPLATE_URI, LintSamples.DUPLICATE_RULE), Request("8", "initialize"));

		// Assert
		Assert.Equal(2, messages.Count);
		Assert.Equal(("7", -32002), ErrorOf(messages[0]));
		Assert.Equal("8", messages[1].GetProperty("id").GetRawText());
		Assert.True(messages[1].TryGetProperty("result", out _));
	}

	/// <summary>A second <c>initialize</c> is refused, an unknown request is refused with -32601 and an unknown notification is dropped.</summary>
	[Fact]
	public void Request_SecondInitializeOrUnknownMethod_IsRefused()
	{
		// Act
		(_, List<JsonElement> messages) = Serve(
			Request("1", "initialize"),
			Notification("$/setTrace"),
			Request("2", "initialize"),
			Request("3", "textDocument/hover"),
			Request("4", "exit"));

		// Assert
		Assert.Equal(4, messages.Count);
		Assert.Equal(("2", -32600), ErrorOf(messages[1]));
		Assert.Equal(("3", -32601), ErrorOf(messages[2]));
		Assert.Equal(("4", -32601), ErrorOf(messages[3]));
	}

	/// <summary>After <c>shutdown</c> every request is refused with -32600 and every notification but <c>exit</c> is dropped.</summary>
	[Fact]
	public void Request_AfterShutdown_IsRefusedAndNotificationsAreDropped()
	{
		// Act
		(int exitCode, List<JsonElement> messages) = Serve(
			Request("1", "initialize"),
			Request("2", "shutdown"),
			Request("3", "shutdown"),
			Request("4", "initialize"),
			DidOpen(TEMPLATE_URI, LintSamples.DUPLICATE_RULE),
			DidClose(TEMPLATE_URI),
			Notification("exit"));

		// Assert
		Assert.Equal(0, exitCode);
		Assert.Equal(4, messages.Count);
		Assert.Equal(("3", -32600), ErrorOf(messages[2]));
		Assert.Equal(("4", -32600), ErrorOf(messages[3]));
	}

	/// <summary>
	/// An opened template publishes what reading it found, ordered by place, with lines and columns counted from 0 in UTF-16 code
	/// units: the character of two units before the third finding counts twice.
	/// </summary>
	[Fact]
	public void DidOpen_TemplateWithReadingErrors_PublishesThemWithUtf16Positions()
	{
		// Act
		List<JsonElement> messages = Open(DidOpen(TEMPLATE_URI, ASTRAL, 4));

		// Assert
		(string uri, int? version, string[] findings) = Published(Assert.Single(messages));
		Assert.Equal(TEMPLATE_URI, uri);
		Assert.Equal(4, version);
		Assert.Equal(["0:0-0:13 1 TX0204 textextract", "1:6-1:17 2 TX0112 textextract", "1:14-1:17 1 TX0105 textextract"], findings);
		Assert.Equal(
			"'zzz' is not a field option; the options are carry, backfill, collect, required, key and placeholder.",
			messages[0].GetProperty("params").GetProperty("diagnostics")[2].GetProperty("message").GetString());
	}

	/// <summary>The text sent as raw UTF-8 rather than as escapes gives the same places.</summary>
	[Fact]
	public void DidOpen_RawUtf8Text_CountsUtf16CodeUnits()
	{
		// Arrange
		byte[] open = Frame("{\"jsonrpc\":\"2.0\",\"method\":\"textDocument/didOpen\",\"params\":{\"textDocument\":{\"uri\":\"file:///a.textextract\",\"text\":\"textextract 1\\nfield A `\U0001F600+` zzz\\n\"}}}");

		// Act
		List<JsonElement> messages = Open(open);

		// Assert
		(_, int? version, string[] findings) = Published(Assert.Single(messages));
		Assert.Null(version);
		Assert.Equal("1:14-1:17 1 TX0105 textextract", findings[2]);
	}

	/// <summary>A template that reads without an error publishes what the linter finds, with the severity of each finding.</summary>
	/// <param name="label">The template.</param>
	/// <param name="expected">The one finding.</param>
	[Theory]
	[InlineData("duplicate-rule", "4:0-4:25 2 TX0603 textextract")]
	[InlineData("keyword-name", "1:6-1:17 3 TX0606 textextract")]
	public void DidOpen_TemplateWithLinterFindings_PublishesThem(string label, string expected)
	{
		// Arrange
		string text = label == "duplicate-rule" ? LintSamples.DUPLICATE_RULE : LintSamples.KEYWORD_NAME;

		// Act
		List<JsonElement> messages = Open(DidOpen(TEMPLATE_URI, text));

		// Assert
		(_, _, string[] findings) = Published(Assert.Single(messages));
		Assert.Equal([expected], findings);
	}

	/// <summary>The findings of reading and of the linter are published in the order of their places.</summary>
	[Fact]
	public void DidOpen_ReadingWarningAfterALinterFinding_PublishesThemByPlace()
	{
		// Arrange: the linter finds the name of the first field, reading finds that the second one is never referenced.
		const string Text = "textextract 1\nfield input `\\S+`\nfield B `\\S+`\nstate Start\n  match `{{input}}` then emit\n";

		// Act
		List<JsonElement> messages = Open(DidOpen(TEMPLATE_URI, Text));

		// Assert
		(_, _, string[] findings) = Published(Assert.Single(messages));
		Assert.Equal(["1:6-1:17 3 TX0606 textextract", "2:6-2:13 2 TX0112 textextract"], findings);
	}

	/// <summary>A template without findings publishes an empty list.</summary>
	[Fact]
	public void DidOpen_CleanTemplate_PublishesNoFinding()
	{
		// Act
		List<JsonElement> messages = Open(DidOpen(TEMPLATE_URI, LintSamples.CLEAN));

		// Assert
		(string uri, int? version, string[] findings) = Published(Assert.Single(messages));
		Assert.Equal(TEMPLATE_URI, uri);
		Assert.Equal(1, version);
		Assert.Empty(findings);
	}

	/// <summary>A document with the extension of a catalog is read as a catalog; any other as a template.</summary>
	[Fact]
	public void DidOpen_Catalog_PublishesTheDiagnosticsOfReadingACatalog()
	{
		// Act
		List<JsonElement> messages = Open(DidOpen(CATALOG_URI, BAD_CATALOG), DidOpen(TEMPLATE_URI, BAD_CATALOG));

		// Assert
		Assert.Equal(2, messages.Count);
		(string uri, _, string[] catalog) = Published(messages[0]);
		(_, _, string[] template) = Published(messages[1]);
		Assert.Equal(CATALOG_URI, uri);
		Assert.Equal(["0:0-0:21 1 TX0011 textextract", "0:0-0:21 1 TX2010 textextract", "1:0-1:10 1 TX0011 textextract"], catalog);
		Assert.DoesNotContain(template, static finding => finding.Contains("TX2010", StringComparison.Ordinal));
		Assert.Contains(template, static finding => finding.Contains("TX0002", StringComparison.Ordinal));
	}

	/// <summary>The path of the URI decides, without its query and fragment and ignoring the case of the extension.</summary>
	/// <param name="document">The URI of the document.</param>
	/// <param name="catalog">Whether it is read as a catalog.</param>
	[Theory]
	[InlineData("file:///work/index.textextract-catalog?v=2", true)]
	[InlineData("file:///work/index.textextract-catalog#frag", true)]
	[InlineData("file:///work/INDEX.TEXTEXTRACT-CATALOG", true)]
	[InlineData("index.textextract-catalog?v=2", true)]
	[InlineData("file:///work/ports.textextract?x=.textextract-catalog", false)]
	[InlineData("file:///work/ports.textextract", false)]
	public void Collect_Uri_ReadsACatalogByTheExtensionOfItsPath(string document, bool catalog)
	{
		// Act
		IReadOnlyList<LspDiagnostic> findings = LspDiagnostics.Collect(document, BAD_CATALOG, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(catalog, findings.Any(static finding => finding.Code == "TX2010"));
	}

	/// <summary>Lines are counted as the readers count them: a carriage return alone ends one, a carriage return and a line feed end one.</summary>
	[Fact]
	public void DidOpen_CarriageReturnLineEnds_CountsTheLinesOfTheReader()
	{
		// Arrange
		const string Text = "textextract 1\r\nfield A `\\S+`\rfield B `\\S+`\rstate Start\r\n  match `{{A}}` then emit\r";

		// Act
		List<JsonElement> messages = Open(DidOpen(TEMPLATE_URI, Text));

		// Assert
		(_, _, string[] findings) = Published(Assert.Single(messages));
		Assert.Equal(["2:6-2:13 2 TX0112 textextract"], findings);
	}

	/// <summary>A finding without a place lands on the first line, one beyond the document on its last place, and the severities are 1, 2 and 3.</summary>
	/// <param name="line">The line of the engine.</param>
	/// <param name="column">The column of the engine.</param>
	/// <param name="severity">The severity of the engine.</param>
	/// <param name="expected">The range and severity of the protocol.</param>
	[Theory]
	[InlineData(0, 0, DiagnosticSeverity.Warning, "0:0-0:5 2")]
	[InlineData(2, 0, DiagnosticSeverity.Error, "1:0-1:3 1")]
	[InlineData(2, 2, DiagnosticSeverity.Info, "1:1-1:3 3")]
	[InlineData(1, 40, DiagnosticSeverity.Error, "0:5-0:5 1")]
	[InlineData(9, 2, DiagnosticSeverity.Error, "1:1-1:3 1")]
	public void Convert_Position_IsZeroBasedAndInsideTheDocument(int line, int column, DiagnosticSeverity severity, string expected)
	{
		// Act
		LspDiagnostic converted = LspDiagnostics.Convert(new Diagnostic("TX1010", severity, "No rule matched.", line, column), [5, 3]);

		// Assert
		string range = string.Create(
			CultureInfo.InvariantCulture,
			$"{converted.Range.Start.Line}:{converted.Range.Start.Character}-{converted.Range.End.Line}:{converted.Range.End.Character} {converted.Severity}");
		Assert.Equal(expected, range);
		Assert.Equal("TX1010", converted.Code);
		Assert.Equal("textextract", converted.Source);
		Assert.Equal("No rule matched.", converted.Message);
	}

	/// <summary>A change publishes the findings of the whole new text, that of the last change, with the new version.</summary>
	[Fact]
	public void DidChange_WholeText_PublishesTheFindingsOfTheNewText()
	{
		// Arrange
		byte[] change = DidChange(TEMPLATE_URI, 2, new JsonObject { ["text"] = LintSamples.DUPLICATE_RULE }, new JsonObject { ["text"] = LintSamples.CLEAN });

		// Act
		List<JsonElement> messages = Open(DidOpen(TEMPLATE_URI, LintSamples.DUPLICATE_RULE), change, DidChange(TEMPLATE_URI, 3, new JsonObject { ["text"] = LintSamples.DUPLICATE_RULE }));

		// Assert
		Assert.Equal(3, messages.Count);
		(_, int? cleanVersion, string[] clean) = Published(messages[1]);
		(_, int? againVersion, string[] again) = Published(messages[2]);
		Assert.Equal(2, cleanVersion);
		Assert.Empty(clean);
		Assert.Equal(3, againVersion);
		Assert.Equal(["4:0-4:25 2 TX0603 textextract"], again);
	}

	/// <summary>A change of a part of the text, which the server does not ask for, is ignored.</summary>
	[Fact]
	public void DidChange_PartOfTheText_IsIgnored()
	{
		// Arrange
		JsonObject part = new()
		{
			["range"] = new JsonObject
			{
				["start"] = new JsonObject { ["line"] = 0, ["character"] = 0 },
				["end"] = new JsonObject { ["line"] = 0, ["character"] = 1 },
			},
			["text"] = LintSamples.DUPLICATE_RULE,
		};

		// Act
		List<JsonElement> messages = Open(DidChange(TEMPLATE_URI, 2, new JsonObject { ["text"] = LintSamples.CLEAN }, part));

		// Assert
		Assert.Empty(messages);
	}

	/// <summary>Closing a document publishes an empty list for it, without a version.</summary>
	[Fact]
	public void DidClose_Document_ClearsItsFindings()
	{
		// Act
		List<JsonElement> messages = Open(DidOpen(TEMPLATE_URI, LintSamples.DUPLICATE_RULE), DidClose(TEMPLATE_URI));

		// Assert
		Assert.Equal(2, messages.Count);
		(string uri, int? version, string[] findings) = Published(messages[1]);
		Assert.Equal(TEMPLATE_URI, uri);
		Assert.Null(version);
		Assert.False(messages[1].GetProperty("params").TryGetProperty("version", out _));
		Assert.Empty(findings);
	}

	/// <summary>A notification that cannot be used is dropped without an answer and the session goes on.</summary>
	/// <param name="label">What is wrong.</param>
	/// <param name="notification">The notification.</param>
	[Theory]
	[MemberData(nameof(UnusableNotifications))]
	public void Notification_WithUnusableParameters_IsDropped(string label, string notification)
	{
		// Act
		(int exitCode, List<JsonElement> messages) = Serve(Request("1", "initialize"), Frame(notification), Request("2", "shutdown"), Notification("exit"));

		// Assert
		Assert.Equal(0, exitCode);
		Assert.True(messages.Count == 2, label);
		Assert.Equal("2", messages[1].GetProperty("id").GetRawText());
	}

	/// <summary>A message that is no request and no notification is answered with -32600 and the session goes on.</summary>
	/// <param name="label">What is wrong.</param>
	/// <param name="message">The message.</param>
	/// <param name="id">The identifier of the error.</param>
	[Theory]
	[MemberData(nameof(InvalidMessages))]
	public void Message_NotARequestOrNotification_IsAnsweredWithAnInvalidRequest(string label, string message, string id)
	{
		// Act
		(int exitCode, List<JsonElement> messages) = Serve(Frame(message), Request("1", "initialize"), Request("2", "shutdown"), Notification("exit"));

		// Assert
		Assert.Equal(0, exitCode);
		Assert.True(messages.Count == 3, label);
		Assert.Equal((id, -32600), ErrorOf(messages[0]));
	}

	/// <summary>An answer of the client needs no answer.</summary>
	[Fact]
	public void Message_ResponseOfTheClient_IsIgnored()
	{
		// Act
		(_, List<JsonElement> messages) = Serve(Frame("""{"jsonrpc":"2.0","id":5,"result":{}}"""), Frame("""{"jsonrpc":"2.0","id":6,"error":{"code":-1,"message":"x"}}"""));

		// Assert
		Assert.Empty(messages);
	}

	/// <summary>Content that is not JSON in UTF-8 is answered with -32700 under a null identifier and the session goes on.</summary>
	/// <param name="content">The content, in hexadecimal.</param>
	[Theory]
	[InlineData("7B")]
	[InlineData("")]
	[InlineData("7B22FF223A317D")]
	[InlineData("7B7D7B7D")]
	public void Message_NotJson_IsAnsweredWithAParseError(string content)
	{
		// Act
		(int exitCode, List<JsonElement> messages) = Serve(Frame(Convert.FromHexString(content)), Request("1", "initialize"), Request("2", "shutdown"), Notification("exit"));

		// Assert
		Assert.Equal(0, exitCode);
		Assert.Equal(3, messages.Count);
		Assert.Equal(("null", -32700), ErrorOf(messages[0]));
	}

	/// <summary>A header block without a usable length is answered with one -32700 and the next message is read again.</summary>
	/// <param name="broken">The bytes before a request.</param>
	[Theory]
	[InlineData("Content-Type: application/json\r\n\r\n")]
	[InlineData("Content-Length: abc\r\n\r\n{\"jsonrpc\":\"2.0\"}")]
	[InlineData("Content-Length: -5\r\n\r\n")]
	[InlineData("Content-Length: 99999999999999999999\r\n\r\n")]
	[InlineData("X-Content-Length: 2\r\n\r\n{}")]
	[InlineData("no header at all\r\n\r\n")]
	public void Frame_WithoutAUsableLength_IsAnsweredWithAParseErrorAndTheSessionGoesOn(string broken)
	{
		// Act
		(_, List<JsonElement> messages) = Serve(Encoding.ASCII.GetBytes(broken), Request("1", "initialize"));

		// Assert
		Assert.Equal(2, messages.Count);
		Assert.Equal(("null", -32700), ErrorOf(messages[0]));
		Assert.Equal("1", messages[1].GetProperty("id").GetRawText());
		Assert.True(messages[1].TryGetProperty("result", out _));
	}

	/// <summary>The length header is read ignoring case, other headers are ignored, and empty lines between messages are skipped.</summary>
	[Fact]
	public void Frame_OtherHeadersAndEmptyLines_AreIgnored()
	{
		// Arrange
		string content = """{"jsonrpc":"2.0","id":1,"method":"initialize"}""";
		byte[] frame = Encoding.ASCII.GetBytes("\r\n\r\ncontent-length:" + content.Length.ToString(CultureInfo.InvariantCulture) + "\r\nContent-Type: application/vscode-jsonrpc; charset=utf-8\r\n\r\n" + content);

		// Act
		(_, List<JsonElement> messages) = Serve(frame);

		// Assert
		Assert.Equal("1", Assert.Single(messages).GetProperty("id").GetRawText());
	}

	/// <summary>
	/// A header that follows a long run of unread bytes on the same line is still found, also one that lies across the end of the
	/// 1024 bytes that are kept of a line.
	/// </summary>
	/// <param name="length">The number of unread bytes before the header.</param>
	[Theory]
	[InlineData(1010)]
	[InlineData(5002)]
	public void Frame_HeaderAfterALongLineOfBytes_IsFound(int length)
	{
		// Arrange
		byte[] unread = Encoding.ASCII.GetBytes(new string('a', length - 1) + "}");

		// Act
		(_, List<JsonElement> messages) = Serve(unread, Request("1", "initialize"));

		// Assert
		Assert.Equal("1", Assert.Single(messages).GetProperty("id").GetRawText());
	}

	/// <summary>A message of 8 MiB is read; one byte more is skipped, answered with -32600 and the next message is read.</summary>
	[Fact]
	public void Frame_LongerThanEightMebibytes_IsSkippedAndAnswered()
	{
		// Arrange
		const int Limit = 8_388_608;
		byte[] longest = Padded("""{"jsonrpc":"2.0","id":1,"method":"initialize"}""", Limit);
		byte[] tooLong = Padded("""{"jsonrpc":"2.0","id":2,"method":"shutdown"}""", Limit + 1);

		// Act
		(_, List<JsonElement> messages) = Serve(Frame(longest), Frame(tooLong), Request("3", "textDocument/hover"));

		// Assert
		Assert.Equal(3, messages.Count);
		Assert.True(messages[0].TryGetProperty("result", out _));
		Assert.Equal(("null", -32600), ErrorOf(messages[1]));
		Assert.Contains("8388608", messages[1].GetProperty("error").GetProperty("message").GetString(), StringComparison.Ordinal);
		Assert.Equal(("3", -32601), ErrorOf(messages[2]));
	}

	/// <summary>Input that ends inside a message ends the session with 1; only a skipped message was answered.</summary>
	/// <param name="input">The bytes of the input.</param>
	/// <param name="answers">The number of answers.</param>
	[Theory]
	[InlineData("Content-Len", 0)]
	[InlineData("Content-Length: 100\r\n", 0)]
	[InlineData("Content-Length: 100\r\n\r\n{\"jsonrpc\":\"2.0\"}", 0)]
	[InlineData("Content-Length: 9000000\r\n\r\nabc", 1)]
	public void Input_EndingInsideAMessage_EndsTheSession(string input, int answers)
	{
		// Act
		(int exitCode, List<JsonElement> messages) = Serve(Encoding.ASCII.GetBytes(input));

		// Assert
		Assert.Equal(1, exitCode);
		Assert.Equal(answers, messages.Count);
	}

	/// <summary>Messages that arrive a few bytes at a time are put together.</summary>
	[Fact]
	public void Input_InSmallPieces_IsPutTogether()
	{
		// Arrange
		byte[] session = Join(Request("1", "initialize"), DidOpen(TEMPLATE_URI, LintSamples.DUPLICATE_RULE), Request("2", "shutdown"), Notification("exit"));
		using PiecewiseStream input = new(session, 3);
		using MemoryStream output = new();

		// Act
		int exitCode = LspServer.Run(input, output, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(0, exitCode);
		List<JsonElement> messages = Frames(output.ToArray());
		Assert.Equal(3, messages.Count);
		(_, _, string[] findings) = Published(messages[1]);
		Assert.Equal(["4:0-4:25 2 TX0603 textextract"], findings);
	}

	/// <summary>A stream that fails ends the session with 1, whether it is the input or the output.</summary>
	/// <param name="failing">The stream that fails.</param>
	[Theory]
	[InlineData("input")]
	[InlineData("output")]
	public void Stream_Failing_EndsTheSessionWithOne(string failing)
	{
		// Arrange
		using Stream input = failing == "input" ? new FailingStream() : new MemoryStream(Join(Request("1", "initialize")));
		using Stream output = failing == "output" ? new FailingStream() : new MemoryStream();

		// Act
		int exitCode = LspServer.Run(input, output, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(1, exitCode);
	}

	/// <summary>The token cancels a session that waits for a message that does not come.</summary>
	[Fact]
	public void Run_CancelledWhileWaitingForAMessage_Throws()
	{
		// Arrange
		using BlockedStream input = new();
		using MemoryStream output = new();
		using CancellationTokenSource cancellation = new(TimeSpan.FromMilliseconds(200));

		// Act
		Exception? failure = Record.Exception(() => LspServer.Run(input, output, cancellation.Token));
		input.Release();

		// Assert
		Assert.IsAssignableFrom<OperationCanceledException>(failure);
		Assert.Empty(output.ToArray());
	}

	/// <summary>A cancelled <c>lsp</c> run ends like the other commands: one line on standard error and exit code 130.</summary>
	/// <param name="commandLine">The command and its arguments, separated by blanks.</param>
	[Theory]
	[InlineData("lsp")]
	[InlineData("lsp --stdio")]
	public void Application_CancelledToken_ExitsWithTheCancelledCode(string commandLine)
	{
		ArgumentNullException.ThrowIfNull(commandLine);

		// Arrange
		using MemoryStream standardOutput = new();
		using MemoryStream standardError = new();
		using CancellationTokenSource cancellation = new();
		cancellation.Cancel();

		// Act
		int exitCode = ConverterApplication.Run(commandLine.Split(' '), standardOutput, standardError, cancellation.Token);

		// Assert
		Assert.Equal(130, exitCode);
		Assert.Empty(standardOutput.ToArray());
		Assert.Equal("error: cancelled\n", Texts.StrictUtf8(standardError.ToArray()));
	}

	/// <summary><c>lsp</c> accepts <c>--stdio</c> once and nothing else.</summary>
	/// <param name="commandLine">The command and its arguments, separated by blanks.</param>
	/// <param name="error">The one line of standard error.</param>
	[Theory]
	[InlineData("lsp --bogus", "error: unknown option '--bogus'\n")]
	[InlineData("lsp --STDIO", "error: unknown option '--STDIO'\n")]
	[InlineData("lsp --stdio --bogus", "error: unknown option '--bogus'\n")]
	[InlineData("lsp --stdio --stdio", "error: option '--stdio' is given more than once\n")]
	[InlineData("lsp extra", "error: surplus argument 'extra'; usage: lsp [--stdio]\n")]
	[InlineData("lsp -", "error: surplus argument '-'; usage: lsp [--stdio]\n")]
	[InlineData("lsp extra --stdio", "error: surplus argument 'extra'; usage: lsp [--stdio]\n")]
	[InlineData("lsp --stdio extra", "error: surplus argument 'extra'; usage: lsp [--stdio]\n")]
	public void Application_LspWithAnyOtherArgument_IsAUsageError(string commandLine, string error)
	{
		ArgumentNullException.ThrowIfNull(commandLine);

		// Arrange: the token is cancelled, so that a command that took the arguments would end at once and not read the standard
		// input of the test run.
		using MemoryStream standardOutput = new();
		using MemoryStream standardError = new();
		using CancellationTokenSource cancellation = new();
		cancellation.Cancel();

		// Act
		int exitCode = ConverterApplication.Run(commandLine.Split(' '), standardOutput, standardError, cancellation.Token);

		// Assert
		Assert.Equal(2, exitCode);
		Assert.Empty(standardOutput.ToArray());
		Assert.Equal(error, Texts.StrictUtf8(standardError.ToArray()));
	}

	/// <summary>The program serves a session on its standard streams, writes nothing else and ends at <c>exit</c> while its input is still open.</summary>
	/// <param name="commandLine">The command and its arguments, separated by blanks.</param>
	[Theory]
	[InlineData("lsp")]
	[InlineData("lsp --stdio")]
	public void Program_Session_IsServedOnTheStandardStreams(string commandLine)
	{
		ArgumentNullException.ThrowIfNull(commandLine);

		// Arrange
		byte[] session = Join(Request("1", "initialize"), Notification("initialized"), DidOpen(TEMPLATE_URI, LintSamples.DUPLICATE_RULE), Request("2", "shutdown"), Notification("exit"));

		// Act
		ProbeResult result = RunWithOpenInput(commandLine.Split(' '), session);

		// Assert
		result.AssertExitCode(0);
		Assert.Empty(result.StandardErrorBytes);
		List<JsonElement> messages = Frames(result.StandardOutputBytes);
		Assert.Equal(3, messages.Count);
		(_, _, string[] findings) = Published(messages[1]);
		Assert.Equal(["4:0-4:25 2 TX0603 textextract"], findings);
	}

	/// <summary>A program whose standard input is closed at once ends with 1 and writes nothing.</summary>
	[Fact]
	public void Program_ClosedInput_ExitsOneWithoutOutput()
	{
		// Act
		ProbeResult result = ConverterProbe.Run(["lsp"]);

		// Assert
		result.AssertExitCode(1);
		Assert.Empty(result.StandardOutputBytes);
		Assert.Empty(result.StandardErrorBytes);
	}

	private static (int ExitCode, List<JsonElement> Messages) Serve(params ReadOnlySpan<Message> frames)
	{
		using MemoryStream input = new(Join(frames));
		using MemoryStream output = new();
		int exitCode = LspServer.Run(input, output, TestContext.Current.CancellationToken);
		return (exitCode, Frames(output.ToArray()));
	}

	// Serves an initialized session and gives what the server sent after its answer to "initialize".
	private static List<JsonElement> Open(params ReadOnlySpan<Message> frames)
	{
		(_, List<JsonElement> messages) = Serve([Request("0", "initialize"), Notification("initialized"), .. frames]);
		messages.RemoveAt(0);
		return messages;
	}

	private static byte[] Join(params ReadOnlySpan<Message> parts)
	{
		using MemoryStream joined = new();
		foreach (byte[] part in parts)
		{
			joined.Write(part);
		}

		return joined.ToArray();
	}

	private static byte[] Frame(byte[] content) => Join(Encoding.ASCII.GetBytes("Content-Length: " + content.Length.ToString(CultureInfo.InvariantCulture) + "\r\n\r\n"), content);

	private static byte[] Frame(string content) => Frame(Encoding.UTF8.GetBytes(content));

	// A message followed by blanks up to a length, which is still the same message.
	private static byte[] Padded(string content, int length)
	{
		byte[] bytes = new byte[length];
		Array.Fill(bytes, (byte)' ');
		Encoding.UTF8.GetBytes(content).CopyTo(bytes, 0);
		return bytes;
	}

	private static byte[] Request(string id, string method) => Frame("{\"jsonrpc\":\"2.0\",\"id\":" + id + ",\"method\":\"" + method + "\",\"params\":{}}");

	private static byte[] Notification(string method) => Frame("{\"jsonrpc\":\"2.0\",\"method\":\"" + method + "\",\"params\":{}}");

	private static byte[] DocumentNotification(string method, JsonObject parameters) =>
		Frame(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = method, ["params"] = parameters }.ToJsonString());

	private static byte[] DidOpen(string uri, string text, int version = 1) =>
		DocumentNotification("textDocument/didOpen", new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = uri, ["languageId"] = "textextract", ["version"] = version, ["text"] = text } });

	private static byte[] DidChange(string uri, int version, params ReadOnlySpan<JsonObject> changes)
	{
		JsonArray array = [];
		foreach (JsonObject change in changes)
		{
			array.Add((JsonNode)change.DeepClone());
		}

		return DocumentNotification("textDocument/didChange", new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = uri, ["version"] = version }, ["contentChanges"] = array });
	}

	private static byte[] DidClose(string uri) => DocumentNotification("textDocument/didClose", new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = uri } });

	// Reads the messages of the server, each exactly one header with its length and then that many bytes.
	private static List<JsonElement> Frames(byte[] output)
	{
		const string Header = "Content-Length: ";
		List<JsonElement> messages = [];
		int position = 0;
		while (position < output.Length)
		{
			int end = output.AsSpan(position).IndexOf("\r\n\r\n"u8);
			Assert.True(end >= 0, "A message has no header end.");
			string header = Encoding.ASCII.GetString(output, position, end);
			Assert.StartsWith(Header, header, StringComparison.Ordinal);
			int length = int.Parse(header[Header.Length..], NumberStyles.None, CultureInfo.InvariantCulture);
			position += end + 4;
			using JsonDocument document = JsonDocument.Parse(output.AsMemory(position, length));
			messages.Add(document.RootElement.Clone());
			position += length;
		}

		return messages;
	}

	private static (string Id, int Code) ErrorOf(JsonElement message)
	{
		Assert.Equal("2.0", message.GetProperty("jsonrpc").GetString());
		Assert.False(message.TryGetProperty("result", out _));
		JsonElement error = message.GetProperty("error");
		Assert.False(string.IsNullOrEmpty(error.GetProperty("message").GetString()));
		return (message.GetProperty("id").GetRawText(), error.GetProperty("code").GetInt32());
	}

	private static (string Uri, int? Version, string[] Findings) Published(JsonElement message)
	{
		Assert.Equal("2.0", message.GetProperty("jsonrpc").GetString());
		Assert.False(message.TryGetProperty("id", out _));
		Assert.Equal("textDocument/publishDiagnostics", message.GetProperty("method").GetString());
		JsonElement parameters = message.GetProperty("params");
		int? version = parameters.TryGetProperty("version", out JsonElement given) ? given.GetInt32() : null;
		string[] findings =
		[
			.. parameters.GetProperty("diagnostics").EnumerateArray().Select(static finding =>
			{
				JsonElement range = finding.GetProperty("range");
				return string.Create(
					CultureInfo.InvariantCulture,
					$"{Place(range.GetProperty("start"))}-{Place(range.GetProperty("end"))} {finding.GetProperty("severity").GetInt32()} {finding.GetProperty("code").GetString()} {finding.GetProperty("source").GetString()}");
			}),
		];
		return (parameters.GetProperty("uri").GetString()!, version, findings);
	}

	private static string Place(JsonElement position) =>
		string.Create(CultureInfo.InvariantCulture, $"{position.GetProperty("line").GetInt32()}:{position.GetProperty("character").GetInt32()}");

	// Starts the program, writes the bytes to its standard input and leaves it open until the program has ended.
	private static ProbeResult RunWithOpenInput(string[] arguments, byte[] input)
	{
		string host = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
		ProcessStartInfo startInfo = new()
		{
			FileName = File.Exists(host) ? host : "dotnet",
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			WorkingDirectory = AppContext.BaseDirectory,
		};
		startInfo.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "GoldBull.Apps.Cli.TextExtract.dll"));
		foreach (string argument in arguments)
		{
			startInfo.ArgumentList.Add(argument);
		}

		using Process process = new() { StartInfo = startInfo };
		using MemoryStream output = new();
		using MemoryStream error = new();
		process.Start();
		Thread outputReader = new(() => process.StandardOutput.BaseStream.CopyTo(output)) { IsBackground = true };
		Thread errorReader = new(() => process.StandardError.BaseStream.CopyTo(error)) { IsBackground = true };
		outputReader.Start();
		errorReader.Start();
		process.StandardInput.BaseStream.Write(input);
		process.StandardInput.BaseStream.Flush();
		bool exited = process.WaitForExit(TimeSpan.FromMinutes(1));
		if (!exited)
		{
			process.Kill(entireProcessTree: true);
		}

		process.StandardInput.Close();
		outputReader.Join();
		errorReader.Join();
		Assert.True(exited, "The server did not end at 'exit' while its input was open.");
		return new ProbeResult(process.ExitCode, output.ToArray(), error.ToArray());
	}

	// A stream that gives at most a few bytes for each read.
	private sealed class PiecewiseStream(byte[] content, int piece) : MemoryStream(content)
	{
		public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, piece));
	}

	// A stream whose reads and writes fail.
	private sealed class FailingStream : MemoryStream
	{
		public override int Read(byte[] buffer, int offset, int count) => throw new IOException("The read failed.");

		public override void Write(byte[] buffer, int offset, int count) => throw new IOException("The write failed.");

		public override void Write(ReadOnlySpan<byte> buffer) => throw new IOException("The write failed.");
	}

	// A stream whose read waits until it is released, or for ten seconds so that a server that ignores its token cannot hang the run.
	private sealed class BlockedStream : MemoryStream
	{
		private readonly ManualResetEventSlim _released = new();

		public override int Read(byte[] buffer, int offset, int count)
		{
			_ = _released.Wait(TimeSpan.FromSeconds(10));
			return 0;
		}

		internal void Release() => _released.Set();

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				_released.Dispose();
			}

			base.Dispose(disposing);
		}
	}
}
