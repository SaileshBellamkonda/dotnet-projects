// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization.Metadata;
using System.Text.Unicode;

namespace GoldBull.Apps.Cli.TextExtract.LanguageServer;

/// <summary>
/// The <c>lsp</c> command: a language server for editors that speaks JSON-RPC 2.0 over standard input and output and publishes the
/// diagnostics of the documents it is sent. Standard input and output is the only transport; the option <c>--stdio</c>, which
/// editors pass to name it, is accepted and changes nothing.
/// </summary>
/// <remarks>
/// <para>
/// It handles the requests <c>initialize</c> and <c>shutdown</c> and the notifications <c>initialized</c>, <c>exit</c>,
/// <c>textDocument/didOpen</c>, <c>textDocument/didChange</c> and <c>textDocument/didClose</c>, and sends
/// <c>textDocument/publishDiagnostics</c> (see <see cref="LspDiagnostics"/>). Each change sends the whole text; a partial change is
/// ignored. Closing a document clears its diagnostics. The server keeps no document, reads no file and offers no other feature.
/// </para>
/// <para>
/// A message that cannot be read, or is not a request or a notification, is answered with an error and the session goes on. A
/// request before <c>initialize</c> is answered with <c>-32002</c>, one after <c>shutdown</c> with <c>-32600</c> and one for another
/// method with <c>-32601</c>. A notification is never answered: one that comes at the wrong time, names another method or has
/// unusable parameters is dropped.
/// </para>
/// <para>
/// The session ends with <c>exit</c> or with the end of the input. The exit code is 0 for <c>exit</c> after <c>shutdown</c> and 1
/// otherwise, also when a stream fails.
/// </para>
/// </remarks>
internal sealed class LspServer
{
	/// <summary>
	/// The name of the command.
	/// </summary>
	internal const string COMMAND = "lsp";

	/// <summary>
	/// The option by which an editor names the transport of the standard streams.
	/// </summary>
	internal const string STDIO_OPTION = "--stdio";

	/// <summary>
	/// The synopsis of the command, shown with a usage error of the command line.
	/// </summary>
	internal const string SYNOPSIS = COMMAND + " [" + STDIO_OPTION + "]";

	/// <summary>
	/// The exit code of a session that did not end with <c>exit</c> after <c>shutdown</c>.
	/// </summary>
	internal const int EXIT_NOT_SHUT_DOWN = 1;

	/// <summary>
	/// The version of JSON-RPC of every message.
	/// </summary>
	internal const string JSON_RPC_VERSION = "2.0";

	private const int PARSE_ERROR = -32700;
	private const int INVALID_REQUEST = -32600;
	private const int METHOD_NOT_FOUND = -32601;
	private const int SERVER_NOT_INITIALIZED = -32002;
	private const int FULL_SYNC = 1;
	private const string SERVER_NAME = "textextract";
	private const string PUBLISH_DIAGNOSTICS = "textDocument/publishDiagnostics";

	private readonly Stream _output;
	private bool _initialized;
	private bool _shutDown;

	private LspServer(Stream output) => _output = output;

	/// <summary>
	/// Serves one session.
	/// </summary>
	/// <param name="input">The stream of the messages of the client.</param>
	/// <param name="output">The stream that receives the messages of the server and nothing else.</param>
	/// <param name="cancellationToken">The token that cancels the session, also while no message arrives.</param>
	/// <returns>The exit code: <see cref="ExitCodes.SUCCESS"/> or <see cref="EXIT_NOT_SHUT_DOWN"/>.</returns>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled.</exception>
	internal static int Run(Stream input, Stream output, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(input);
		ArgumentNullException.ThrowIfNull(output);

		LspFraming framing = new(input);
		LspServer server = new(output);
		try
		{
			while (true)
			{
				switch (framing.Read(out byte[] content, cancellationToken))
				{
					case LspFrameKind.Message:
						if (server.Handle(content, cancellationToken) is { } exitCode)
						{
							return exitCode;
						}

						break;
					case LspFrameKind.Malformed:
						server.SendError(null, PARSE_ERROR, "the message has no usable Content-Length header");
						break;
					case LspFrameKind.TooLarge:
						server.SendError(null, INVALID_REQUEST, "the message is longer than " + LspFraming.MAX_CONTENT_BYTES.ToString(CultureInfo.InvariantCulture) + " bytes");
						break;
					default:
						return EXIT_NOT_SHUT_DOWN;
				}
			}
		}
		catch (IOException)
		{
			// The client is gone or a stream failed: nothing can be answered any more.
			return EXIT_NOT_SHUT_DOWN;
		}
	}

	// Gives the text of a string value; null for another value and for an escape that is half of a surrogate pair.
	private static string? TextOf(JsonElement value)
	{
		if (value.ValueKind != JsonValueKind.String)
		{
			return null;
		}

		try
		{
			return value.GetString();
		}
		catch (InvalidOperationException)
		{
			return null;
		}
	}

	// A lookup by name unescapes member names and throws for one that is half of a surrogate pair, so the names of a message are
	// all read before the first lookup.
	private static bool HasReadableNames(JsonElement message)
	{
		try
		{
			foreach (JsonProperty member in message.EnumerateObject())
			{
				_ = member.Name;
			}

			return true;
		}
		catch (InvalidOperationException)
		{
			return false;
		}
	}

	private static LspDocumentParams? ReadParams(JsonElement message)
	{
		if (!message.TryGetProperty("params", out JsonElement value))
		{
			return null;
		}

		try
		{
			return value.Deserialize(LspJsonContext.Default.LspDocumentParams);
		}
		catch (JsonException)
		{
			return null;
		}
	}

	// Handles the content of one message; a value is the exit code that ends the session.
	private int? Handle(byte[] content, CancellationToken cancellationToken)
	{
		if (!Utf8.IsValid(content))
		{
			SendError(null, PARSE_ERROR, "the message is not valid UTF-8");
			return null;
		}

		JsonDocument document;
		try
		{
			document = JsonDocument.Parse(content);
		}
		catch (JsonException)
		{
			SendError(null, PARSE_ERROR, "the message is not valid JSON");
			return null;
		}

		using (document)
		{
			return Dispatch(document.RootElement, cancellationToken);
		}
	}

	private int? Dispatch(JsonElement message, CancellationToken cancellationToken)
	{
		if (message.ValueKind != JsonValueKind.Object)
		{
			SendError(null, INVALID_REQUEST, "the message is not an object");
			return null;
		}

		if (!HasReadableNames(message))
		{
			SendError(null, INVALID_REQUEST, "the message has a member name that is not text");
			return null;
		}

		bool hasId = message.TryGetProperty("id", out JsonElement idValue);
		JsonElement? id = hasId && (idValue.ValueKind == JsonValueKind.Number || TextOf(idValue) is not null) ? idValue : null;

		if (!message.TryGetProperty("method", out JsonElement methodValue))
		{
			// A response needs no answer; the server sends no request, so there is nothing to match it with.
			if (!message.TryGetProperty("result", out _) && !message.TryGetProperty("error", out _))
			{
				SendError(id, INVALID_REQUEST, "the message has no method");
			}

			return null;
		}

		bool isVersion2 = message.TryGetProperty("jsonrpc", out JsonElement version) && TextOf(version) == JSON_RPC_VERSION;
		if (!isVersion2 || TextOf(methodValue) is not { } method || (hasId && id is null))
		{
			SendError(id, INVALID_REQUEST, "the message is not a JSON-RPC 2.0 request or notification");
			return null;
		}

		if (id is { } requestId)
		{
			Answer(requestId, method);
			return null;
		}

		return Notify(method, message, cancellationToken);
	}

	private void Answer(JsonElement id, string method)
	{
		if (_shutDown)
		{
			SendError(id, INVALID_REQUEST, "the server has been shut down");
		}
		else if (method == "initialize")
		{
			if (_initialized)
			{
				SendError(id, INVALID_REQUEST, "the server is already initialized");
				return;
			}

			_initialized = true;
			LspCapabilities capabilities = new(new LspTextDocumentSync(OpenClose: true, FULL_SYNC));
			Send(new LspInitializeResponse(id, new LspInitializeResult(capabilities, new LspServerInfo(SERVER_NAME))), LspJsonContext.Default.LspInitializeResponse);
		}
		else if (!_initialized)
		{
			SendError(id, SERVER_NOT_INITIALIZED, "the server is not initialized");
		}
		else if (method == "shutdown")
		{
			_shutDown = true;
			Send(new LspShutdownResponse(id), LspJsonContext.Default.LspShutdownResponse);
		}
		else
		{
			SendError(id, METHOD_NOT_FOUND, "the method is not supported");
		}
	}

	private int? Notify(string method, JsonElement message, CancellationToken cancellationToken)
	{
		if (method == "exit")
		{
			return _shutDown ? ExitCodes.SUCCESS : EXIT_NOT_SHUT_DOWN;
		}

		// Before initialization and after shutdown every other notification is dropped; "initialized" needs nothing.
		if (!_initialized || _shutDown)
		{
			return null;
		}

		switch (method)
		{
			case "textDocument/didOpen":
				if (ReadParams(message)?.TextDocument is { Uri: { } opened, Text: { } text } item)
				{
					Publish(opened, item.Version, LspDiagnostics.Collect(opened, text, cancellationToken));
				}

				break;
			case "textDocument/didChange":
				if (ReadParams(message) is { TextDocument: { Uri: { } changed } document, ContentChanges: [.., { Range: null, Text: { } replaced }] })
				{
					Publish(changed, document.Version, LspDiagnostics.Collect(changed, replaced, cancellationToken));
				}

				break;
			case "textDocument/didClose":
				if (ReadParams(message)?.TextDocument is { Uri: { } closed })
				{
					Publish(closed, version: null, []);
				}

				break;
		}

		return null;
	}

	private void Publish(string uri, int? version, IReadOnlyList<LspDiagnostic> diagnostics) =>
		Send(new LspNotification(PUBLISH_DIAGNOSTICS, new LspPublishDiagnosticsParams(uri, version, diagnostics)), LspJsonContext.Default.LspNotification);

	private void SendError(JsonElement? id, int code, string message) =>
		Send(new LspErrorResponse(id, new LspError(code, message)), LspJsonContext.Default.LspErrorResponse);

	private void Send<T>(T message, JsonTypeInfo<T> typeInfo) => LspFraming.Write(_output, JsonSerializer.SerializeToUtf8Bytes(message, typeInfo));
}
