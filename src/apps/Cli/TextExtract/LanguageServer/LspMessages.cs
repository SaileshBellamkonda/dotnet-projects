// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.LanguageServer;

/// <summary>
/// A place in a document.
/// </summary>
/// <param name="Line">The 0-based line.</param>
/// <param name="Character">The 0-based offset in the line, in UTF-16 code units.</param>
internal sealed record LspPosition(int Line, int Character);

/// <summary>
/// A part of a document.
/// </summary>
/// <param name="Start">The first place.</param>
/// <param name="End">The place after the last one.</param>
internal sealed record LspRange(LspPosition Start, LspPosition End);

/// <summary>
/// One finding of a document, as the editor shows it.
/// </summary>
/// <param name="Range">Where it is.</param>
/// <param name="Severity">1 for an error, 2 for a warning, 3 for an information.</param>
/// <param name="Code">The code of the engine.</param>
/// <param name="Source">Who found it.</param>
/// <param name="Message">What it says.</param>
internal sealed record LspDiagnostic(LspRange Range, int Severity, string Code, string Source, string Message);

/// <summary>
/// The parameters of <c>textDocument/publishDiagnostics</c>.
/// </summary>
/// <param name="Uri">The document.</param>
/// <param name="Version">The version of the document the findings are about, when known.</param>
/// <param name="Diagnostics">Every finding of the document; an empty list clears them.</param>
internal sealed record LspPublishDiagnosticsParams(string Uri, int? Version, IReadOnlyList<LspDiagnostic> Diagnostics);

/// <summary>
/// A notification of the server.
/// </summary>
/// <param name="Method">The method.</param>
/// <param name="Params">The parameters.</param>
internal sealed record LspNotification(string Method, LspPublishDiagnosticsParams Params)
{
	/// <summary>
	/// Gets the version of JSON-RPC.
	/// </summary>
	public string Jsonrpc { get; } = LspServer.JSON_RPC_VERSION;
}

/// <summary>
/// How the client sends documents.
/// </summary>
/// <param name="OpenClose">Whether it says when a document is opened and closed.</param>
/// <param name="Change">1 when each change sends the whole text.</param>
internal sealed record LspTextDocumentSync(bool OpenClose, int Change);

/// <summary>
/// What the server offers.
/// </summary>
/// <param name="TextDocumentSync">How documents are sent.</param>
internal sealed record LspCapabilities(LspTextDocumentSync TextDocumentSync);

/// <summary>
/// Who the server is.
/// </summary>
/// <param name="Name">The name of the server.</param>
internal sealed record LspServerInfo(string Name);

/// <summary>
/// The result of <c>initialize</c>.
/// </summary>
/// <param name="Capabilities">What the server offers.</param>
/// <param name="ServerInfo">Who the server is.</param>
internal sealed record LspInitializeResult(LspCapabilities Capabilities, LspServerInfo ServerInfo);

/// <summary>
/// The answer to <c>initialize</c>.
/// </summary>
/// <param name="Id">The identifier of the request.</param>
/// <param name="Result">The result.</param>
internal sealed record LspInitializeResponse(JsonElement Id, LspInitializeResult Result)
{
	/// <summary>
	/// Gets the version of JSON-RPC.
	/// </summary>
	public string Jsonrpc { get; } = LspServer.JSON_RPC_VERSION;
}

/// <summary>
/// The answer to <c>shutdown</c>.
/// </summary>
/// <param name="Id">The identifier of the request.</param>
internal sealed record LspShutdownResponse(JsonElement Id)
{
	/// <summary>
	/// Gets the version of JSON-RPC.
	/// </summary>
	public string Jsonrpc { get; } = LspServer.JSON_RPC_VERSION;

	/// <summary>
	/// Gets the result, which is always <c>null</c> and is written all the same.
	/// </summary>
	[JsonIgnore(Condition = JsonIgnoreCondition.Never)]
	public JsonElement? Result { get; }
}

/// <summary>
/// Why a message was not accepted.
/// </summary>
/// <param name="Code">The error code of JSON-RPC or of the language server protocol.</param>
/// <param name="Message">A short reason.</param>
internal sealed record LspError(int Code, string Message);

/// <summary>
/// The answer to a message that was not accepted.
/// </summary>
/// <param name="Id">The identifier of the request, or <see langword="null"/> when none can be told; it is written either way.</param>
/// <param name="Error">The error.</param>
internal sealed record LspErrorResponse(
	[property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] JsonElement? Id,
	LspError Error)
{
	/// <summary>
	/// Gets the version of JSON-RPC.
	/// </summary>
	public string Jsonrpc { get; } = LspServer.JSON_RPC_VERSION;
}

/// <summary>
/// The document of a notification of the client; which members are given depends on the method.
/// </summary>
/// <param name="Uri">The document.</param>
/// <param name="Version">The version of the document.</param>
/// <param name="Text">The whole text.</param>
internal sealed record LspTextDocument(string? Uri, int? Version, string? Text);

/// <summary>
/// One change of a document.
/// </summary>
/// <param name="Range">The replaced part of a partial change, which the server does not ask for; <see langword="null"/> when <paramref name="Text"/> is the whole text.</param>
/// <param name="Text">The new text.</param>
internal sealed record LspContentChange(JsonElement? Range, string? Text);

/// <summary>
/// The parameters of <c>textDocument/didOpen</c>, <c>didChange</c> and <c>didClose</c>.
/// </summary>
/// <param name="TextDocument">The document.</param>
/// <param name="ContentChanges">The changes of <c>didChange</c>.</param>
internal sealed record LspDocumentParams(LspTextDocument? TextDocument, IReadOnlyList<LspContentChange?>? ContentChanges);
