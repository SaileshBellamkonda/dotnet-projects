// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// The result of decoding a stream of bytes: the application bytes, the replies in order, and the bound that was broken, if any.
/// </summary>
/// <param name="Output">The application bytes.</param>
/// <param name="Replies">The replies, each a command and an option.</param>
/// <param name="Violation">The bound that was broken.</param>
internal sealed record DecodeResult(byte[] Output, IReadOnlyList<(byte Command, byte Option)> Replies, TelnetViolation Violation);

/// <summary>
/// Drives a <see cref="TelnetCodec"/> over chunks of bytes the way the receive loop does.
/// </summary>
internal static class CodecDriver
{
	/// <summary>Decodes a stream, cut into the given chunk sizes (the last size repeats), with one codec.</summary>
	/// <param name="stream">The bytes the device sent.</param>
	/// <param name="chunkSizes">The sizes of the chunks; empty for one chunk.</param>
	/// <returns>The application bytes, the replies, and the violation.</returns>
	internal static DecodeResult Run(ReadOnlySpan<byte> stream, params ReadOnlySpan<int> chunkSizes)
	{
		TelnetCodec codec = new();
		List<byte> output = [];
		List<(byte Command, byte Option)> replies = [];
		List<(byte Command, byte Option)> chunkReplies = [];
		int position = 0;
		int index = 0;
		while (position < stream.Length)
		{
			int size = chunkSizes.Length == 0 ? stream.Length : chunkSizes[Math.Min(index, chunkSizes.Length - 1)];
			size = Math.Min(Math.Max(size, 1), stream.Length - position);
			ReadOnlySpan<byte> chunk = stream.Slice(position, size);
			byte[] buffer = new byte[chunk.Length];
			chunkReplies.Clear();
			int written = codec.Decode(chunk, buffer, chunkReplies);
			Assert.True(written <= chunk.Length, "The codec wrote more bytes than it was given.");
			output.AddRange(buffer.AsSpan(0, written).ToArray());
			replies.AddRange(chunkReplies);
			position += size;
			index++;
		}

		return new DecodeResult([.. output], replies, codec.Violation);
	}

	/// <summary>Converts text to bytes.</summary>
	/// <param name="text">ASCII text.</param>
	/// <returns>The bytes.</returns>
	internal static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);
}

/// <summary>
/// The Telnet codec: pure byte-level decoding of what a device sends, the refusal of every option, the bounds, and the escaping of what is written.
/// </summary>
public sealed class TelnetCodecTests
{
	private const byte IAC = TelnetCodec.IAC;

	private const byte DO = TelnetCodec.DO;

	private const byte DONT = TelnetCodec.DONT;

	private const byte WILL = TelnetCodec.WILL;

	private const byte WONT = TelnetCodec.WONT;

	private const byte SB = TelnetCodec.SB;

	private const byte SE = TelnetCodec.SE;

	[Theory]
	[InlineData("")]
	[InlineData("A")]
	[InlineData("Router> show version\r\n")]
	public void PlainData_PassesThroughUnchanged(string text)
	{
		DecodeResult result = CodecDriver.Run(CodecDriver.Ascii(text));

		Assert.Equal(text, Encoding.ASCII.GetString(result.Output));
		Assert.Empty(result.Replies);
	}

	[Fact]
	public void LargePlainData_PassesThroughUnchanged()
	{
		string text = string.Concat(Enumerable.Repeat("The quick brown fox jumps over the lazy dog. ", 400));

		DecodeResult result = CodecDriver.Run(CodecDriver.Ascii(text));

		Assert.Equal(text, Encoding.ASCII.GetString(result.Output));
	}

	[Theory]
	[InlineData((byte)0)]
	[InlineData((byte)1)]
	[InlineData((byte)24)]
	[InlineData((byte)31)]
	[InlineData((byte)255)]
	public void Do_IsAnsweredWithWont_ForTheSameOption(byte option)
	{
		DecodeResult result = CodecDriver.Run([IAC, DO, option, (byte)'A']);

		Assert.Equal("A", Encoding.ASCII.GetString(result.Output));
		Assert.Equal([(WONT, option)], result.Replies);
	}

	[Theory]
	[InlineData((byte)0)]
	[InlineData((byte)1)]
	[InlineData((byte)3)]
	[InlineData((byte)255)]
	public void Will_IsAnsweredWithDont_ForTheSameOption(byte option)
	{
		DecodeResult result = CodecDriver.Run([IAC, WILL, option, (byte)'A']);

		Assert.Equal("A", Encoding.ASCII.GetString(result.Output));
		Assert.Equal([(DONT, option)], result.Replies);
	}

	[Theory]
	[InlineData(DONT)]
	[InlineData(WONT)]
	public void DontAndWont_NeedNoAnswer_BecauseNothingIsEnabled(byte command)
	{
		DecodeResult result = CodecDriver.Run([IAC, command, 1, IAC, command, 255, IAC, command, 0]);

		Assert.Empty(result.Output);
		Assert.Empty(result.Replies);
	}

	[Fact]
	public void OptionValue255_IsTheOption_NotTheStartOfANewCommand()
	{
		DecodeResult result = CodecDriver.Run([IAC, DO, 255, (byte)'A']);

		Assert.Equal("A", Encoding.ASCII.GetString(result.Output));
		Assert.Equal([(WONT, (byte)255)], result.Replies);
	}

	[Fact]
	public void RepeatedDo_IsAnsweredOnce_UntilTheDeviceWithdrawsIt()
	{
		DecodeResult repeated = CodecDriver.Run([IAC, DO, 1, IAC, DO, 1, IAC, DO, 1]);
		DecodeResult withdrawn = CodecDriver.Run([IAC, DO, 1, IAC, DONT, 1, IAC, DO, 1]);

		Assert.Equal([(WONT, (byte)1)], repeated.Replies);
		Assert.Equal([(WONT, (byte)1), (WONT, (byte)1)], withdrawn.Replies);
	}

	[Fact]
	public void RepeatedWill_IsAnsweredOnce_UntilTheDeviceWithdrawsIt()
	{
		DecodeResult repeated = CodecDriver.Run([IAC, WILL, 3, IAC, WILL, 3]);
		DecodeResult withdrawn = CodecDriver.Run([IAC, WILL, 3, IAC, WONT, 3, IAC, WILL, 3]);

		Assert.Equal([(DONT, (byte)3)], repeated.Replies);
		Assert.Equal([(DONT, (byte)3), (DONT, (byte)3)], withdrawn.Replies);
	}

	[Fact]
	public void DoAndWillOfTheSameOption_AreTrackedIndependently()
	{
		DecodeResult result = CodecDriver.Run([IAC, DO, 1, IAC, WILL, 1, IAC, DO, 1, IAC, WILL, 1]);

		Assert.Equal([(WONT, (byte)1), (DONT, (byte)1)], result.Replies);
	}

	[Fact]
	public void BackToBackRequests_AreAnsweredInOrder_ForDoAndWillOnly()
	{
		DecodeResult result = CodecDriver.Run([IAC, DO, 1, IAC, WILL, 3, IAC, DONT, 24, (byte)'x']);

		Assert.Equal("x", Encoding.ASCII.GetString(result.Output));
		Assert.Equal([(WONT, (byte)1), (DONT, (byte)3)], result.Replies);
	}

	[Fact]
	public void DoubledIac_IsOneLiteralByte()
	{
		DecodeResult one = CodecDriver.Run([IAC, IAC]);
		DecodeResult three = CodecDriver.Run([IAC, IAC, IAC, IAC, IAC, IAC]);
		DecodeResult surrounded = CodecDriver.Run([(byte)'A', IAC, IAC, (byte)'B']);

		Assert.Equal((byte[])[0xFF], one.Output);
		Assert.Equal((byte[])[0xFF, 0xFF, 0xFF], three.Output);
		Assert.Equal((byte[])[(byte)'A', 0xFF, (byte)'B'], surrounded.Output);
	}

	[Theory]
	[InlineData((byte)0x00)]
	[InlineData((byte)0x11)]
	[InlineData((byte)0x13)]
	public void NulXonAndXoff_AreDropped(byte control)
	{
		DecodeResult result = CodecDriver.Run([(byte)'A', control, (byte)'B']);

		Assert.Equal("AB", Encoding.ASCII.GetString(result.Output));
	}

	[Theory]
	[InlineData((byte)241)]
	[InlineData((byte)242)]
	[InlineData((byte)243)]
	[InlineData((byte)244)]
	[InlineData((byte)245)]
	[InlineData((byte)246)]
	[InlineData((byte)247)]
	[InlineData((byte)248)]
	[InlineData((byte)249)]
	public void SingleByteCommands_AreConsumed_WithoutDesynchronizing(byte command)
	{
		DecodeResult result = CodecDriver.Run([IAC, command, (byte)'A']);

		Assert.Equal("A", Encoding.ASCII.GetString(result.Output));
		Assert.Empty(result.Replies);
	}

	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	public void Negotiation_SplitAtEveryPoint_GivesTheSameResult(int split)
	{
		byte[] stream = [(byte)'A', IAC, DO, 7, (byte)'B', IAC, WILL, 9, (byte)'C'];

		DecodeResult whole = CodecDriver.Run(stream);
		DecodeResult cut = CodecDriver.Run(stream, split);

		Assert.Equal(whole.Output, cut.Output);
		Assert.Equal(whole.Replies, cut.Replies);
	}

	[Fact]
	public void Subnegotiation_IsDiscarded_Whole_Split_OrOneByteAtATime()
	{
		byte[] stream = [(byte)'A', IAC, SB, 31, 0, 80, 0, 24, IAC, SE, (byte)'B', IAC, SB, 1, IAC, IAC, 2, IAC, SE, (byte)'C'];

		foreach (int[] chunks in (int[][])[[], [1], [2], [3], [5, 1, 7], [4, 4, 4, 4]])
		{
			DecodeResult result = CodecDriver.Run(stream, chunks);

			Assert.Equal("ABC", Encoding.ASCII.GetString(result.Output));
			Assert.Empty(result.Replies);
			Assert.Equal(TelnetViolation.None, result.Violation);
		}
	}

	[Fact]
	public void EmptySubnegotiation_ProducesNothing()
	{
		DecodeResult result = CodecDriver.Run([IAC, SB, IAC, SE, (byte)'X']);

		Assert.Equal("X", Encoding.ASCII.GetString(result.Output));
	}

	[Fact]
	public void Subnegotiation_AtTheLimit_IsAccepted()
	{
		byte[] stream = [IAC, SB, .. new byte[TelnetCodec.MAX_SUBNEGOTIATION_BYTES], IAC, SE, (byte)'X'];

		DecodeResult result = CodecDriver.Run(stream, 100);

		Assert.Equal("X", Encoding.ASCII.GetString(result.Output));
		Assert.Equal(TelnetViolation.None, result.Violation);
	}

	[Fact]
	public void Subnegotiation_BeyondTheLimit_IsAViolation_AndTheCodecStops()
	{
		byte[] stream = [IAC, SB, .. new byte[TelnetCodec.MAX_SUBNEGOTIATION_BYTES + 1], IAC, SE, (byte)'X'];

		DecodeResult result = CodecDriver.Run(stream, 100);

		Assert.Equal(TelnetViolation.SubnegotiationTooLong, result.Violation);
		Assert.Empty(result.Output);
	}

	[Fact]
	public void Subnegotiation_ThatNeverEnds_StaysBounded_AndReportsTheViolation()
	{
		TelnetCodec codec = new();
		List<(byte Command, byte Option)> replies = [];
		byte[] output = new byte[1];
		_ = codec.Decode([IAC, SB], new byte[2], replies);

		Stopwatch watch = Stopwatch.StartNew();
		for (int i = 0; i < 100_000 && codec.Violation == TelnetViolation.None; i++)
		{
			Assert.Equal(0, codec.Decode([0x42], output, replies));
		}

		Assert.Equal(TelnetViolation.SubnegotiationTooLong, codec.Violation);
		Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5));
	}

	[Fact]
	public void EscapedIacInsideASubnegotiation_CountsAsContent()
	{
		byte[] stream = [IAC, SB, .. Enumerable.Repeat((byte)IAC, TelnetCodec.MAX_SUBNEGOTIATION_BYTES + 2)];

		DecodeResult result = CodecDriver.Run(stream);

		Assert.Equal(TelnetViolation.SubnegotiationTooLong, result.Violation);
	}

	[Fact]
	public void NegotiationBudget_IsAViolation_WhenTheDeviceKeepsTheCodecAnswering()
	{
		// DO / DONT cycles on one option: every DO after a DONT is answered again, so the device can make the codec talk for as long as it likes; the budget ends that.
		List<byte> stream = [];
		for (int i = 0; i < TelnetCodec.MAX_NEGOTIATION_REPLIES + 5; i++)
		{
			stream.AddRange([IAC, DO, 1, IAC, DONT, 1]);
		}

		DecodeResult result = CodecDriver.Run([.. stream], 64);

		Assert.Equal(TelnetViolation.TooManyNegotiations, result.Violation);
		Assert.Equal(TelnetCodec.MAX_NEGOTIATION_REPLIES, result.Replies.Count);
	}

	[Fact]
	public void AfterAViolation_TheCodecDecodesNothingMore()
	{
		TelnetCodec codec = new();
		List<(byte Command, byte Option)> replies = [];
		_ = codec.Decode([IAC, SB, .. new byte[TelnetCodec.MAX_SUBNEGOTIATION_BYTES + 1]], new byte[TelnetCodec.MAX_SUBNEGOTIATION_BYTES + 3], replies);

		int written = codec.Decode([(byte)'A', IAC, DO, 1], new byte[4], replies);

		Assert.Equal(TelnetViolation.SubnegotiationTooLong, codec.Violation);
		Assert.Equal(0, written);
		Assert.Empty(replies);
	}

	[Fact]
	public void RealisticLoginTranscript_StripsTheProtocol()
	{
		byte[] banner = CodecDriver.Ascii("Welcome to sw01\r\nUser Access Verification\r\n");
		byte[] prompt = CodecDriver.Ascii("Username: ");
		byte[] stream = [.. banner, IAC, WILL, 1, IAC, DO, 3, IAC, SB, 31, 0, 80, 0, 24, IAC, SE, .. prompt];

		DecodeResult result = CodecDriver.Run(stream, 16);

		Assert.Equal(Encoding.ASCII.GetString(banner) + Encoding.ASCII.GetString(prompt), Encoding.ASCII.GetString(result.Output));
		Assert.Equal([(DONT, (byte)1), (WONT, (byte)3)], result.Replies);
	}

	[Fact]
	public void OutputBuffer_ShorterThanTheInput_IsRefused()
	{
		TelnetCodec codec = new();

		_ = Assert.Throws<ArgumentException>(() => codec.Decode(new byte[8], new byte[7], []));
		_ = Assert.Throws<ArgumentNullException>(() => codec.Decode(new byte[1], new byte[1], null!));
	}

	[Fact]
	public void EscapeForWrite_ReturnsTheSameArray_WhenThereIsNothingToEscape()
	{
		byte[] data = CodecDriver.Ascii("configure terminal");

		Assert.Same(data, TelnetCodec.EscapeForWrite(data));
		Assert.Empty(TelnetCodec.EscapeForWrite([]));
		_ = Assert.Throws<ArgumentNullException>(static () => TelnetCodec.EscapeForWrite(null!));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void EscapeForWrite_DoublesAnIacByte_AtAnyPosition(int position)
	{
		byte[] data = [(byte)'A', (byte)'B', (byte)'C'];
		data[position] = IAC;

		byte[] escaped = TelnetCodec.EscapeForWrite(data);

		Assert.Equal(data.Length + 1, escaped.Length);
		Assert.Equal(data[..(position + 1)], escaped[..(position + 1)]);
		Assert.Equal(IAC, escaped[position + 1]);
	}

	[Fact]
	public void EscapeForWrite_DoublesEveryIacByte_AndIsTheInverseOfDecode()
	{
		byte[] data = [.. Enumerable.Range(0, 4096).Select(static i => i % 37 == 0 ? IAC : (byte)(i % 200))];

		byte[] escaped = TelnetCodec.EscapeForWrite(data);
		DecodeResult decoded = CodecDriver.Run(escaped.Where(static b => b is not (0x00 or 0x11 or 0x13)).ToArray(), 61);

		Assert.Equal(data.Length + data.Count(static b => b == IAC), escaped.Length);
		Assert.Equal(data.Where(static b => b is not (0x00 or 0x11 or 0x13)), decoded.Output);
		Assert.Empty(decoded.Replies);
	}
}
