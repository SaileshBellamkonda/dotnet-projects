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

public sealed partial class LanguageServerTests
{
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
}
