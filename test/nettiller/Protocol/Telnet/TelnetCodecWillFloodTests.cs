// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// The reply budget of the codec against a device that keeps offering an option of its own (WILL) and withdrawing it (WONT): the budget ends the exchange, as it does for requests of the codec (DO).
/// </summary>
public sealed class TelnetCodecWillFloodTests
{
	private const byte IAC = TelnetCodec.IAC;

	[Fact]
	public void WillAndWontCycles_AreAViolation_WhenTheyKeepTheCodecAnswering()
	{
		// WILL / WONT cycles on one option: every WILL after a WONT is answered again with DONT, so the device could make the codec talk for as long as it likes; the budget ends that.
		List<byte> stream = [];
		for (int i = 0; i < TelnetCodec.MAX_NEGOTIATION_REPLIES + 5; i++)
		{
			stream.AddRange([IAC, TelnetCodec.WILL, 1, IAC, TelnetCodec.WONT, 1]);
		}

		DecodeResult result = CodecDriver.Run([.. stream], 64);

		Assert.Equal(TelnetViolation.TooManyNegotiations, result.Violation);
		Assert.Equal(TelnetCodec.MAX_NEGOTIATION_REPLIES, result.Replies.Count);
		Assert.All(result.Replies, static reply => Assert.Equal((TelnetCodec.DONT, (byte)1), reply));
	}
}
