// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// What the codec reports about the flow control of the device: XOFF asks for the output to stop, XON lets it go on, and neither byte ever reaches the text.
/// </summary>
public sealed class TelnetFlowControlCodecTests
{
	private const byte XON = 0x11;

	private const byte XOFF = 0x13;

	private static bool Decode(TelnetCodec codec, params ReadOnlySpan<byte> chunk)
	{
		byte[] buffer = new byte[chunk.Length];
		_ = codec.Decode(chunk, buffer, []);
		return codec.IsOutputHeld;
	}

	[Fact]
	public void New_Codec_HoldsNothing()
	{
		TelnetCodec codec = new();

		Assert.False(codec.IsOutputHeld);
	}

	[Fact]
	public void Xoff_HoldsTheOutput_UntilXon()
	{
		TelnetCodec codec = new();

		bool afterXoff = Decode(codec, (byte)'a', XOFF, (byte)'b');
		bool afterXon = Decode(codec, XON);

		Assert.True(afterXoff);
		Assert.False(afterXon);
	}

	[Fact]
	public void Xoff_StaysHeld_AcrossChunksWithoutXon()
	{
		TelnetCodec codec = new();

		_ = Decode(codec, XOFF);
		bool later = Decode(codec, (byte)'p', (byte)'r', (byte)'o', (byte)'m', (byte)'p', (byte)'t');

		Assert.True(later);
	}

	[Fact]
	public void TheLastByteOfAChunk_DecidesTheState()
	{
		TelnetCodec codec = new();

		bool xonLast = Decode(codec, XOFF, XON);
		bool xoffLast = Decode(codec, XON, XOFF);

		Assert.False(xonLast);
		Assert.True(xoffLast);
	}

	[Fact]
	public void XoffInsideASubnegotiation_IsNotFlowControl()
	{
		TelnetCodec codec = new();

		bool held = Decode(codec, TelnetCodec.IAC, TelnetCodec.SB, 24, 1, XOFF, TelnetCodec.IAC, TelnetCodec.SE);

		Assert.False(held);
	}

	[Fact]
	public void XoffInLastChunk_IsTrueOnlyForTheChunkThatHeldTheByte()
	{
		TelnetCodec codec = new();
		byte[] first = [(byte)'a', XOFF];
		byte[] second = [(byte)'b'];
		byte[] third = [XON];

		_ = codec.Decode(first, new byte[first.Length], []);
		bool afterXoff = codec.XoffInLastChunk;
		_ = codec.Decode(second, new byte[second.Length], []);
		bool afterText = codec.XoffInLastChunk;
		_ = codec.Decode(third, new byte[third.Length], []);
		bool afterXon = codec.XoffInLastChunk;

		Assert.True(afterXoff);
		Assert.False(afterText);
		Assert.False(afterXon);
	}

	[Fact]
	public void XonAndXoff_NeverReachTheText()
	{
		TelnetCodec codec = new();
		byte[] input = [(byte)'a', XOFF, (byte)'b', XON, XOFF, (byte)'c', XON, 0, (byte)'d'];
		byte[] output = new byte[input.Length];

		int written = codec.Decode(input, output, []);

		Assert.Equal("abcd", Encoding.ASCII.GetString(output, 0, written));
	}
}
