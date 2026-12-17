// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

public sealed partial class ReadEngineLimitTests
{
	/// <summary>
	/// Verifies that output whose carriage returns split no line end is read at once: no time passes.
	/// </summary>
	[Fact]
	public async Task ReadAvailableAsync_WithoutASplitLineEnd_ReturnsAtOnce()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("10%\r20%\r\ndone\r");
		ReadEngine engine = NewEngine(transport);
		long start = _time.GetTimestamp();

		// Act
		string text = await engine.ReadAvailableAsync(1000, Ct);

		// Assert
		Assert.Equal("10%\n20%\ndone\n", text);
		Assert.Equal(TimeSpan.Zero, _time.GetElapsedTime(start));
	}

	/// <summary>
	/// Verifies that arrivals read as they would in one piece: a line end which two of them share counts once, however far apart they are.
	/// </summary>
	/// <param name="first">The first arrival.</param>
	/// <param name="second">The second arrival.</param>
	/// <param name="third">The third arrival.</param>
	/// <param name="expected">The text of the read.</param>
	[Theory]
	[InlineData("a\r", "\nrouter#", "", "a\nrouter#")]
	[InlineData("a\r", "\r\nrouter#", "", "a\nrouter#")]
	[InlineData("a\r\r", "\n", "router#", "a\nrouter#")]
	[InlineData("a\r", "\r", "\nrouter#", "a\nrouter#")]
	[InlineData("a\r\n\r", "\nrouter#", "", "a\n\nrouter#")]
	[InlineData("a\n", "\r", "\nrouter#", "a\n\nrouter#")]
	[InlineData("a\r\n", "\rrouter#", "", "a\n\nrouter#")]
	[InlineData("10%\r", "router#", "", "10%\nrouter#")]
	public async Task ReadAsync_WhenALineEndIsSplitBetweenArrivals_CountsItOnce(string first, string second, string third, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(third);
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit(first);
		transport.EmitAfter(TimeSpan.FromMilliseconds(200), second);
		if (third.Length > 0)
		{
			transport.EmitAfter(TimeSpan.FromMilliseconds(400), third);
		}

		ReadEngine engine = NewEngine(transport);

		// Act
		ReadResult result = await engine.ReadAsync(new ReadSpec { Patterns = [Prompt()], Timeout = _timeout }, Ct);

		// Assert
		Assert.Equal(expected, result.Text);
	}

	/// <summary>
	/// Verifies that with a separator other than a line feed a split line end is one separator too, and a return that ends no line is one as well.
	/// </summary>
	/// <param name="second">The arrival after one that ends in a return.</param>
	/// <param name="expected">The text of the read.</param>
	[Theory]
	[InlineData("\nrouter#", "a|router#")]
	[InlineData("router#", "a|router#")]
	public async Task ReadAsync_WithAnotherSeparatorAndASplitArrival_ReadsAsOneArrivalWould(string second, string expected)
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("a\r");
		transport.EmitAfter(TimeSpan.FromMilliseconds(200), second);
		ReadEngine engine = NewEngine(transport);
		engine.OutputNewLine = "|";

		// Act
		ReadResult result = await engine.ReadAsync(new ReadSpec { Patterns = [Prompt()], Timeout = _timeout }, Ct);

		// Assert
		Assert.Equal(expected, result.Text);
	}

	/// <summary>
	/// Verifies that a device which sends nothing but returns does not extend a read past its timeout or fill the engine.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenTheDeviceSendsOnlyReturns_EndsAtTheTimeout()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		for (int chunk = 1; chunk <= 30; chunk++)
		{
			transport.EmitAfter(TimeSpan.FromMilliseconds(100 * chunk), new string('\r', 1000));
		}

		ReadEngine engine = NewEngine(transport);
		ReadSpec spec = new() { Patterns = [Prompt()], Timeout = TimeSpan.FromSeconds(2), MaxLength = 100 };
		long start = _time.GetTimestamp();

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.True(result.TimedOut);
		Assert.Equal(spec.Timeout, _time.GetElapsedTime(start));
		Assert.Equal("\n", result.Text);
	}

	/// <summary>
	/// Verifies that returns which arrive together with the close are read with it, also when the arrival holds nothing else.
	/// </summary>
	/// <param name="arrival">The last arrival.</param>
	/// <param name="expected">The text of it.</param>
	[Theory]
	[InlineData("a\r", "a\n")]
	[InlineData("\r", "\n")]
	public async Task ReadAvailableAsync_WithReturnsThatArriveWithTheClose_ReadsThem(string arrival, string expected)
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit(arrival);
		transport.Close();
		ReadEngine engine = NewEngine(transport);

		// Act
		string text = await engine.ReadAvailableAsync(1000, Ct);

		// Assert
		Assert.Equal(expected, text);
	}

	/// <summary>
	/// Verifies that a clear also discards the line end that ended the last arrival: a line feed that comes after it is a line end of its own.
	/// </summary>
	[Fact]
	public async Task Clear_AfterAnArrivalThatEndedInAReturn_ForgetsIt()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("a\r");
		ReadEngine engine = NewEngine(transport);
		_ = await engine.ReadAvailableAsync(1000, Ct);

		// Act
		engine.Clear(1000, Ct);
		transport.Emit("\nrouter#");
		string text = await engine.ReadAvailableAsync(1000, Ct);

		// Assert
		Assert.Equal("\nrouter#", text);
	}

	/// <summary>
	/// Verifies that a return which ends an arrival breaks the line at once, and that what follows adds only what it shows to be more.
	/// </summary>
	/// <param name="first">The first arrival.</param>
	/// <param name="second">The second arrival.</param>
	/// <param name="firstText">What the first read hands out.</param>
	/// <param name="secondText">What the second read hands out.</param>
	[Theory]
	[InlineData("a\r", "\nb", "a\n", "b")]
	[InlineData("a\r", "b", "a\n", "b")]
	[InlineData("a\r\r", "\nb", "a\n", "b")]
	[InlineData("a\r\r", "b", "a\n", "\nb")]
	[InlineData("a\r\n", "\r\nb", "a\n", "\nb")]
	public async Task ReadAvailableAsync_WhenAnArrivalEndsInAReturn_ShowsTheBreakAtOnce(string first, string second, string firstText, string secondText)
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit(first);
		ReadEngine engine = NewEngine(transport);
		long start = _time.GetTimestamp();

		// Act
		string one = await engine.ReadAvailableAsync(1000, Ct);
		TimeSpan waited = _time.GetElapsedTime(start);
		transport.Emit(second);
		string two = await engine.ReadAvailableAsync(1000, Ct);

		// Assert
		Assert.Equal((firstText, secondText), (one, two));
		Assert.Equal(TimeSpan.Zero, waited);
	}

	/// <summary>
	/// Verifies that an insert-line sequence with a huge count ends the read as truncated, without the expanded text.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenAnInsertLineSequenceWouldExpandPastTheLimit_ReturnsTruncated()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("\u001b[999999999L");
		ReadEngine engine = NewEngine(transport);
		engine.RemoveEscapeSequences = true;

		// Act
		ReadResult result = await engine.ReadAsync(new ReadSpec { Patterns = [Prompt()], Timeout = _timeout, MaxLength = 100 }, Ct);

		// Assert
		Assert.True(result.Truncated);
		Assert.Equal(string.Empty, result.Text);
	}

	/// <summary>
	/// Verifies that a line-end expression which runs out of match time is reported as a pattern timeout.
	/// </summary>
	[Fact]
	public async Task ReadAvailableAsync_WhenTheLineEndExpressionTimesOut_ThrowsDeviceReadException()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit(new string('a', 60) + "!");
		ReadEngine engine = NewEngine(transport);
		engine.LineEndExpression = new Regex(@"(a|a?)+\r\n", RegexOptions.None, TimeSpan.FromMilliseconds(1));

		// Act
		DeviceReadException exception = await Assert.ThrowsAsync<DeviceReadException>(() => engine.ReadAvailableAsync(1000, Ct).AsTask());

		// Assert
		Assert.IsType<RegexMatchTimeoutException>(exception.InnerException);
		Assert.DoesNotContain("aaaa", exception.Message, StringComparison.Ordinal);
	}
}
