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
public sealed partial class LanguageServerTests
{
	private const string TEMPLATE_URI = "file:///work/ports.textextract";

	private const string CATALOG_URI = "file:///work/index.textextract-catalog";

	// Not a template and not a catalog: reading it as the one or the other gives different codes.
	private const string BAD_CATALOG = "textextract-catalog 1\nbogus line\n";

	private const string ASTRAL = "textextract 1\nfield A `\U0001F600+` zzz\n";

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
