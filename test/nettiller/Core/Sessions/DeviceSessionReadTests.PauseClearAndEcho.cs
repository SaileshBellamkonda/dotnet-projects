// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class DeviceSessionReadTests
{
	#region PauseAsync, ClearBufferAsync, CommandEchoReadAsync

	/// <summary>
	/// Verifies that data arriving during a pause is kept for the next read and the pause lasts its full duration.
	/// </summary>
	[Fact]
	public async Task PauseAsync_CollectsDataArrivingDuringThePause()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.EmitAfter(TimeSpan.FromMilliseconds(30), "early");
		TimeSpan before = _time.Elapsed;

		// Act
		await session.PauseAsync(TimeSpan.FromMilliseconds(100), Ct);
		string data = await session.ReadAsync(Ct);

		// Assert
		Assert.Equal("early", data);
		Assert.Equal(TimeSpan.FromMilliseconds(100), _time.Elapsed - before);
	}

	/// <summary>
	/// Verifies that clearing the buffer discards channel data and text retained by a pattern read.
	/// </summary>
	[Fact]
	public async Task ClearBufferAsync_DiscardsChannelDataAndRetainedText()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("keep#retained");
		await session.ReadUntilPatternAsync("#", null, RegexOptions.None, Ct);
		transport.Emit("more \u001b[1mdata\u001b[0m");

		// Act
		string cleared = await session.ClearBufferAsync(true, null, Ct);
		string afterwards = await session.ReadAsync(Ct);

		// Assert
		Assert.Equal("retained" + "more data", cleared);
		Assert.Equal(string.Empty, afterwards);
	}

	/// <summary>
	/// Verifies that a missing command echo raises a retriable read timeout that carries the partial output.
	/// </summary>
	[Fact]
	public async Task CommandEchoReadAsync_WhenEchoMissing_ThrowsTimeout()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("something else");

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.CommandEchoReadAsync("show version", TimeSpan.FromSeconds(2), Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.ReadTimeout, exception.FailureKind);
		Assert.True(exception.IsRetriable);
		Assert.Equal("something else", exception.PartialOutput);
	}

	/// <summary>
	/// Verifies that a missing command echo does not leak the command (which can hold a secret) anywhere in the exception:
	/// not in its message and not through an inner exception, whose message would embed the escaped read pattern.
	/// </summary>
	[Fact]
	public async Task CommandEchoReadAsync_WhenEchoMissing_DoesNotLeakTheCommandThroughTheExceptionChain()
	{
		// Arrange
		const string COMMAND = "enable secret 5 $1$Sup3r.S3cret";
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.CommandEchoReadAsync(COMMAND, TimeSpan.FromSeconds(2), Ct));

		// Assert
		Assert.Null(exception.InnerException);
		AssertNoCommandText(exception);
	}

	/// <summary>
	/// Verifies that a send whose command echo never arrives reports a timeout that carries no command text, however the exception is rendered.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheEchoNeverArrives_DoesNotLeakTheCommand()
	{
		// Arrange
		const string COMMAND = "enable secret 5 $1$Sup3r.S3cret";
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);

		// The device swallows the command without echoing it.
		transport.On(COMMAND + "\n", string.Empty);

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.SendCommandAsync(COMMAND, new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(2) }, Ct));

		// Assert
		AssertNoCommandText(exception);
	}

	/// <summary>
	/// Verifies that a configuration line whose echo never arrives reports a timeout that carries no command text, however the exception is rendered.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheEchoNeverArrives_DoesNotLeakTheCommand()
	{
		// Arrange
		const string COMMAND = "username admin secret 0 Sup3r.S3cret";
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);

		// The device swallows the line without echoing it.
		transport.On(COMMAND + "\n", string.Empty);

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.SendConfigAsync([COMMAND], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false, ReadTimeout = TimeSpan.FromSeconds(2), ErrorPattern = string.Empty }, Ct));

		// Assert
		Assert.Null(exception.InnerException);
		AssertNoCommandText(exception);
	}

	/// <summary>
	/// Verifies that a read timeout never quotes the pattern it waited for, which is derived from a command or from the device prompt (a host name).
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WhenTheTextNeverArrives_DoesNotQuoteThePattern()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.ReadUntilPatternAsync("lab-sw-x9q#", TimeSpan.FromSeconds(2), cancellationToken: Ct));

		// Assert
		Assert.DoesNotContain("x9q", exception.ToString(), StringComparison.Ordinal);
		Assert.Matches(@"(?<!\d)2(?!\d)", exception.Message);
	}

	private static void AssertNoCommandText(Exception exception)
	{
		// ToString() prints the message and every inner exception; both the raw and the regular-expression-escaped forms must be absent.
		string rendered = exception.ToString();
		Assert.DoesNotContain("S3cret", rendered, StringComparison.Ordinal);
		Assert.DoesNotContain("Sup3r", rendered, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an echoed prompt before the command echo is dropped.
	/// </summary>
	[Fact]
	public async Task CommandEchoReadAsync_WithPromptBeforeEcho_ReturnsEchoFromTheCommand()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("router#show version\r\noutput");

		// Act
		string echo = await session.CommandEchoReadAsync("show version", TimeSpan.FromSeconds(2), Ct);
		string rest = await session.ReadAsync(Ct);

		// Assert
		Assert.Equal("show version", echo);
		Assert.Equal("\noutput", rest);
	}

	#endregion
}
