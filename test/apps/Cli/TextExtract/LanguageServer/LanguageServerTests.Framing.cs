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
}
