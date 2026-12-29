// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Tests of the frame reader. The expectations are those of RFC 6242 section 4: end-of-message framing (4.3) and chunked framing (4.2).
/// </summary>
public sealed class NetConfFrameReaderTests
{
	private const int LIMIT = 1000;

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static NetConfFrameReader Reader(string bytes, NetConfFraming framing, int limit = LIMIT, int slice = int.MaxValue) =>
		new(new SlicedStream(Encoding.Latin1.GetBytes(bytes), () => slice), limit) { Framing = framing };

	private static async Task<List<string>> ReadAllAsync(NetConfFrameReader reader)
	{
		List<string> messages = [];
		while (await reader.ReadMessageAsync(Token) is { } message)
		{
			messages.Add(Encoding.Latin1.GetString(message));
		}

		return messages;
	}

	/// <summary>Section 4.3: the sequence <c>]]&gt;]]&gt;</c> ends a message, however the bytes are split.</summary>
	/// <param name="slice">The bytes of one read.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(3)]
	[InlineData(4096)]
	public async Task EndOfMessage_SplitsAtTheMarker(int slice)
	{
		List<string> messages = await ReadAllAsync(Reader("<a/>]]>]]><b>]]>]</b>]]>]]>", NetConfFraming.EndOfMessage, slice: slice));

		Assert.Equal(["<a/>", "<b>]]>]</b>"], messages);
	}

	/// <summary>Section 4.3: a partial marker before the marker belongs to the message.</summary>
	[Fact]
	public async Task EndOfMessage_KeepsABracketBeforeTheMarker() => Assert.Equal(["a]"], await ReadAllAsync(Reader("a]]]>]]>", NetConfFraming.EndOfMessage, slice: 1)));

	/// <summary>Line breaks around a marker are not part of a document, and white space after the last message is no message.</summary>
	[Fact]
	public async Task EndOfMessage_SkipsWhiteSpaceBeforeADocument() =>
		Assert.Equal(["<a/>", "<b/>"], await ReadAllAsync(Reader("<a/>]]>]]>\r\n <b/>]]>]]>\n", NetConfFraming.EndOfMessage)));

	/// <summary>Section 4.2: chunks of a message are joined, and <c>LF##LF</c> ends it.</summary>
	/// <param name="slice">The bytes of one read.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(5)]
	[InlineData(4096)]
	public async Task Chunked_JoinsTheChunks(int slice)
	{
		List<string> messages = await ReadAllAsync(Reader("\n#4\n<rpc\n#2\n/>\n##\n\n#1\nx\n##\n", NetConfFraming.Chunked, slice: slice));

		Assert.Equal(["<rpc/>", "x"], messages);
	}

	/// <summary>Section 4.2: the data of a chunk is any octets, the markers of both framings included.</summary>
	[Fact]
	public async Task Chunked_TreatsMarkersInTheDataAsData() =>
		Assert.Equal(["]]>]]>\n##\n"], await ReadAllAsync(Reader("\n#10\n]]>]]>\n##\n\n##\n", NetConfFraming.Chunked)));

	/// <summary>Section 4.2: the syntax of a chunk header allows nothing else than a size from 1 to 4294967295 without a leading zero.</summary>
	/// <param name="bytes">The bytes of the peer.</param>
	[Theory]
	[InlineData("x")]
	[InlineData("\nx")]
	[InlineData("\n#0\n\n##\n")]
	[InlineData("\n#01\na\n##\n")]
	[InlineData("\n#+1\na\n##\n")]
	[InlineData("\n#-1\na\n##\n")]
	[InlineData("\n# 1\na\n##\n")]
	[InlineData("\n#1 \na\n##\n")]
	[InlineData("\n#0x1\na\n##\n")]
	[InlineData("\n#1\r\na\n##\n")]
	[InlineData("\n#\n")]
	[InlineData("\n##\n")]
	[InlineData("\n#1\nab\n##\n")]
	[InlineData("\n#1\na\n##x")]
	[InlineData("\n#4294967296\n")]
	[InlineData("\n#11111111111111111111111111111111")]
	public async Task Chunked_RefusesWhatTheSyntaxDoesNotAllow(string bytes) =>
		_ = await Assert.ThrowsAsync<DeviceProtocolException>(() => ReadAllAsync(Reader(bytes, NetConfFraming.Chunked)));

	/// <summary>A chunk that announces more than the limit is refused before its data arrives; the largest size of section 4.2 is one.</summary>
	/// <param name="bytes">The bytes of the peer, which end after the header.</param>
	[Theory]
	[InlineData("\n#4294967295\n")]
	[InlineData("\n#1001\n")]
	[InlineData("\n#1\na\n#1000\n")]
	public async Task Chunked_RefusesAChunkOverTheLimitAtItsHeader(string bytes) =>
		_ = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => ReadAllAsync(Reader(bytes, NetConfFraming.Chunked)));

	/// <summary>A message of exactly the limit is read in either framing, and one byte more is refused.</summary>
	/// <param name="framing">The framing.</param>
	/// <param name="length">The length of the message.</param>
	[Theory]
	[InlineData(0, LIMIT)]
	[InlineData(0, LIMIT + 1)]
	[InlineData(1, LIMIT)]
	[InlineData(1, LIMIT + 1)]
	public async Task TheLimit_IsTheLengthOfTheMessage(int framing, int length)
	{
		string body = new('a', length);
		string bytes = framing == 0 ? $"{body}]]>]]>" : $"\n#{length}\n{body}\n##\n";
		NetConfFrameReader reader = Reader(bytes, (NetConfFraming)framing, slice: 7);

		if (length > LIMIT)
		{
			_ = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => ReadAllAsync(reader));
		}
		else
		{
			Assert.Equal([body], await ReadAllAsync(reader));
		}
	}

	/// <summary>A message that never ends is cut off at the limit: no more than the limit and one read is taken from the peer.</summary>
	[Fact]
	public async Task EndOfMessage_WithoutAnEnd_StopsReadingAtTheLimit()
	{
		SlicedStream stream = new(new byte[1_000_000], static () => 100);
		NetConfFrameReader reader = new(stream, LIMIT);

		_ = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(async () => await reader.ReadMessageAsync(Token));
		Assert.InRange(stream.Position, LIMIT, LIMIT + 200);
	}

	/// <summary>A stream that ends inside a message loses it: an incomplete message is never delivered.</summary>
	/// <param name="framing">The framing.</param>
	/// <param name="bytes">The bytes before the end.</param>
	[Theory]
	[InlineData(0, "<a/>")]
	[InlineData(0, "<a/>]]>]]")]
	[InlineData(1, "\n#5\nab")]
	[InlineData(1, "\n#1\na")]
	[InlineData(1, "\n#1\na\n#")]
	[InlineData(1, "\n#")]
	public async Task AStreamThatEndsInAMessage_IsALostConnection(int framing, string bytes) =>
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => ReadAllAsync(Reader(bytes, (NetConfFraming)framing)));

	/// <summary>After the <c>hello</c> the framing changes, and the bytes already read belong to the new one.</summary>
	[Fact]
	public async Task AChangeOfFraming_AppliesToTheBytesAlreadyRead()
	{
		NetConfFrameReader reader = Reader("<hello/>]]>]]>\n#1\nx\n##\n", NetConfFraming.EndOfMessage);

		_ = await reader.ReadMessageAsync(Token);
		Assert.True(reader.HasBufferedContent);
		reader.Framing = NetConfFraming.Chunked;

		Assert.Equal("x"u8.ToArray(), await reader.ReadMessageAsync(Token));
		Assert.False(reader.HasBufferedContent);
	}

	/// <summary>A cancelled read ends at once.</summary>
	[Fact]
	public async Task ACancelledRead_Ends()
	{
		using CancellationTokenSource cancel = new();
		await cancel.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await Reader("<a/>]]>]]>", NetConfFraming.EndOfMessage).ReadMessageAsync(cancel.Token));
	}

	/// <summary>A failure of the stream is a lost connection.</summary>
	[Fact]
	public async Task AFailureOfTheStream_IsALostConnection()
	{
		NetConfFrameReader reader = new(new SlicedStream([1], static () => throw new IOException("canary")), LIMIT);

		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await reader.ReadMessageAsync(Token));
		Assert.DoesNotContain("canary", failure.Message, StringComparison.Ordinal);
	}
}
