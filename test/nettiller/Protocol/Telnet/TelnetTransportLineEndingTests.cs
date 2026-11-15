// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// Tests of the line ends that the Telnet transport writes: the network virtual terminal ends a line with a carriage return and a line feed, so the transport turns a bare line feed of the text it is given into that pair, and leaves every
/// other byte alone.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TelnetTransportLineEndingTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies what reaches the device for a write: a bare line feed becomes a carriage return and a line feed, and a carriage return, a pair that is already there and any other text arrive as they were written.
	/// </summary>
	/// <param name="written">The text given to the transport.</param>
	/// <param name="expected">The text that arrives at the device.</param>
	[Theory]
	[InlineData("show clock\n", "show clock\r\n")]
	[InlineData("show clock\r\n", "show clock\r\n")]
	[InlineData("secret\r", "secret\r")]
	[InlineData("a\n\nb\n", "a\r\n\r\nb\r\n")]
	[InlineData("a\r\nb\nc\r", "a\r\nb\r\nc\r")]
	[InlineData("no line end", "no line end")]
	public async Task Write_TurnsABareLineFeedIntoCarriageReturnLineFeed(string written, string expected)
	{
		// Arrange
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);

		// Act
		await session.Transport.WriteAsync(written, Ct);

		// Assert
		byte[] expectedBytes = Encoding.UTF8.GetBytes(expected);
		Assert.Equal(expectedBytes, await LoopbackDevice.ReadExactlyAsync(session.Server, expectedBytes.Length, Ct));
	}

	/// <summary>
	/// Verifies that every write is judged on its own: a line feed that starts a write is converted even when the write before it ended with a carriage return, because a platform that ends the user name with a carriage return
	/// alone writes its Enter key in the next write, and that is a line of its own and not the second half of the pair before it.
	/// </summary>
	/// <param name="first">The text of the first write.</param>
	/// <param name="second">The text of the second write.</param>
	/// <param name="expected">The text that arrives at the device.</param>
	[Theory]
	[InlineData("admin\r", "\n", "admin\r\r\n")]
	[InlineData("a\r", "\nb", "a\r\r\nb")]
	[InlineData("a\r\n", "\nb", "a\r\n\r\nb")]
	[InlineData("a\r", "", "a\r")]
	public async Task Write_AfterAWriteThatEndedInACarriageReturn_StillConvertsALeadingLineFeed(string first, string second, string expected)
	{
		// Arrange
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);

		// Act
		await session.Transport.WriteAsync(first, Ct);
		await session.Transport.WriteAsync(second, Ct);

		// Assert
		byte[] expectedBytes = Encoding.UTF8.GetBytes(expected);
		Assert.Equal(expectedBytes, await LoopbackDevice.ReadExactlyAsync(session.Server, expectedBytes.Length, Ct));
	}

	/// <summary>
	/// Verifies that text with no bare line feed is returned as it is, without a copy.
	/// </summary>
	[Fact]
	public void EndLines_WithNothingToConvert_ReturnsTheSameInstance()
	{
		// Arrange
		string plain = "show clock\r\n";

		// Act
		string result = TelnetCodec.EndLines(plain);

		// Assert
		Assert.Same(plain, result);
	}

	/// <summary>
	/// Verifies that a line feed at the start of the text is a bare one, whatever an earlier write ended with, and that a line feed inside the text is judged by what precedes it.
	/// </summary>
	/// <param name="text">The text about to be written.</param>
	/// <param name="expected">The text that is written.</param>
	[Theory]
	[InlineData("\nshow", "\r\nshow")]
	[InlineData("a\nb", "a\r\nb")]
	[InlineData("a\r\nb\n", "a\r\nb\r\n")]
	public void EndLines_WithABareLineFeed_ConvertsIt(string text, string expected)
	{
		// Act
		string result = TelnetCodec.EndLines(text);

		// Assert
		Assert.Equal(expected, result);
	}

	/// <summary>
	/// Verifies that empty text is returned as it is.
	/// </summary>
	[Fact]
	public void EndLines_WithEmptyText_ReturnsEmptyText()
	{
		// Act
		string result = TelnetCodec.EndLines(string.Empty);

		// Assert
		Assert.Equal(string.Empty, result);
	}

	/// <summary>
	/// Verifies that missing text is refused.
	/// </summary>
	[Fact]
	public void EndLines_WithNull_Throws()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => TelnetCodec.EndLines(null!));
	}

	/// <summary>
	/// Verifies that a write of the maximum length still fits after the conversion has made it longer: the limit of a write is the one of the text the caller gives.
	/// </summary>
	[Fact]
	public async Task Write_OfALineFeedAtTheLimit_IsNotRefusedForTheCarriageReturnItGains()
	{
		// Arrange
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		string atTheLimit = new string('a', TelnetTransport.MAX_WRITE_BYTES - 1) + "\n";

		byte[] expected = Encoding.UTF8.GetBytes(atTheLimit[..^1] + "\r\n");

		// Act: the device reads while the write runs, because a megabyte does not fit the buffers of the socket.
		Task write = session.Transport.WriteAsync(atTheLimit, Ct).AsTask();
		byte[] received = await LoopbackDevice.ReadExactlyAsync(session.Server, expected.Length, Ct);
		await write;

		// Assert
		Assert.Equal(expected, received);
	}
}
