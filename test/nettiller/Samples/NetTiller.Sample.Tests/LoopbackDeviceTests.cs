// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Sample.SampleTestSupport;

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The loopback device: the prompts it accepts, what it scripts, how the shell answers a line, how a raw wire differs, and what the members of the wire do before and after a connection.
/// </summary>
public sealed class LoopbackDeviceTests
{
	private const string SECRET_PROMPT = "prompt-that-must-not-be-quoted";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData("router#")]
	[InlineData("router> ")]
	[InlineData("host$ \t")]
	[InlineData("%")]
	public void Constructor_WithAPromptThatEndsWithATerminator_IsAccepted(string prompt) => Assert.Equal(prompt, new LoopbackDevice(prompt).Prompt);

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData(SECRET_PROMPT)]
	[InlineData(SECRET_PROMPT + ">\n")]
	[InlineData(SECRET_PROMPT + "\r\n>")]
	[InlineData(SECRET_PROMPT + "> x")]
	public void Constructor_WithAPromptItCannotWorkWith_ThrowsAFixedMessage(string prompt)
	{
		ArgumentException failure = Assert.Throws<ArgumentException>(() => new LoopbackDevice(prompt));

		Assert.StartsWith(LoopbackDevice.INVALID_PROMPT_MESSAGE, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET_PROMPT, failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Constructor_WithoutAPrompt_MakesARawWire() => Assert.Null(new LoopbackDevice(prompt: null).Prompt);

	[Fact]
	public void Constructor_ByDefault_UsesTheDefaultPrompt() => Assert.Equal(LoopbackDevice.DEFAULT_PROMPT, new LoopbackDevice().Prompt);

	[Fact]
	public void Respond_WithoutACommandOrAnOutput_Throws()
	{
		LoopbackDevice device = new();

		_ = Assert.Throws<ArgumentNullException>(() => device.Respond(null!, "output"));
		_ = Assert.Throws<ArgumentNullException>(() => device.Respond("command", null!));
	}

	[Theory]
	[InlineData("")]
	[InlineData("  ")]
	[InlineData("two\nlines")]
	[InlineData("two\rlines")]
	[InlineData(LoopbackDevice.LOGOUT_COMMAND)]
	public void Respond_WithACommandItCannotScript_ThrowsAFixedMessage(string command)
	{
		LoopbackDevice device = new();

		ArgumentException failure = Assert.Throws<ArgumentException>(() => device.Respond(command, "output"));

		Assert.StartsWith(LoopbackDevice.INVALID_COMMAND_MESSAGE, failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Respond_ReturnsTheDevice_ForChaining()
	{
		LoopbackDevice device = new();

		Assert.Same(device, device.Respond("show clock", "12:00:00"));
	}

	[Fact]
	public void TheMembersOfTheWire_BeforeAnyConnection_ThrowAFixedMessage()
	{
		LoopbackDevice device = new();

		Assert.Equal(LoopbackDevice.NO_CONNECTION_MESSAGE, Assert.Throws<InvalidOperationException>(() => device.Send("text")).Message);
		Assert.Equal(LoopbackDevice.NO_CONNECTION_MESSAGE, Assert.Throws<InvalidOperationException>(() => device.Send([1, 2])).Message);
		Assert.Equal(LoopbackDevice.NO_CONNECTION_MESSAGE, Assert.Throws<InvalidOperationException>(device.Close).Message);
		Assert.Equal(LoopbackDevice.NO_CONNECTION_MESSAGE, Assert.Throws<InvalidOperationException>(device.Drop).Message);
		Assert.Equal(LoopbackDevice.NO_CONNECTION_MESSAGE, Assert.Throws<InvalidOperationException>(device.StopReading).Message);
	}

	[Fact]
	public void Send_WithoutTextOrBytes_Throws()
	{
		LoopbackDevice device = new();

		_ = Assert.Throws<ArgumentNullException>(() => device.Send((string)null!));
		_ = Assert.Throws<ArgumentNullException>(() => device.Send((byte[])null!));
	}

	[Fact]
	public async Task AShell_PrintsItsPromptWhenAConnectionIsMade()
	{
		LoopbackDevice device = new("lab> ");
		await using IDeviceTransport transport = await OpenAsync(device);

		string text = await ReadUntilAsync(transport, static text => text.Length > 0);

		Assert.Equal("lab> ", text);
	}

	[Fact]
	public async Task AShell_AnswersALine_WithTheLine_TheScriptedOutputAndThePrompt()
	{
		LoopbackDevice device = new("lab> ");
		_ = device.Respond("show version", "Loopback OS 1.0\nUptime: 3 days\n");
		await using IDeviceTransport transport = await OpenAsync(device);
		_ = await ReadUntilAsync(transport, static text => text.EndsWith("> ", StringComparison.Ordinal));

		await transport.WriteAsync("show version\n", Ct);
		string text = await ReadUntilAsync(transport, static text => text.EndsWith("> ", StringComparison.Ordinal));

		Assert.Equal("show version\r\nLoopback OS 1.0\r\nUptime: 3 days\r\nlab> ", text);
		Assert.Equal(["show version"], device.Commands);
	}

	[Fact]
	public async Task AShell_AnswersABlankLine_WithANewLineAndThePrompt()
	{
		LoopbackDevice device = new("lab> ");
		await using IDeviceTransport transport = await OpenAsync(device);
		_ = await ReadUntilAsync(transport, static text => text.EndsWith("> ", StringComparison.Ordinal));

		await transport.WriteAsync("\r\n", Ct);
		string text = await ReadUntilAsync(transport, static text => text.EndsWith("> ", StringComparison.Ordinal));

		Assert.Equal("\r\nlab> ", text);
		Assert.Equal([string.Empty], device.Commands);
	}

	[Fact]
	public async Task AShell_AnswersACommandThatPrintsNothing_WithTheLineAndThePromptOnly()
	{
		LoopbackDevice device = new("lab> ");
		_ = device.Respond("clear counters", string.Empty);
		await using IDeviceTransport transport = await OpenAsync(device);
		_ = await ReadUntilAsync(transport, static text => text.EndsWith("> ", StringComparison.Ordinal));

		await transport.WriteAsync("clear counters\n", Ct);
		string text = await ReadUntilAsync(transport, static text => text.EndsWith("> ", StringComparison.Ordinal));

		Assert.Equal("clear counters\r\nlab> ", text);
	}

	[Fact]
	public async Task AShell_AnswersACommandNobodyScripted_WithItsRefusal()
	{
		LoopbackDevice device = new("lab> ");
		await using IDeviceTransport transport = await OpenAsync(device);
		_ = await ReadUntilAsync(transport, static text => text.EndsWith("> ", StringComparison.Ordinal));

		await transport.WriteAsync("frobnicate\n", Ct);
		string text = await ReadUntilAsync(transport, static text => text.EndsWith("> ", StringComparison.Ordinal));

		Assert.Equal("frobnicate\r\n% Unknown command.\r\nlab> ", text);
	}

	[Fact]
	public async Task AShell_AnswersALineOnlyWhenItIsComplete_AndAnswersTwoLinesOfOneWriteInOrder()
	{
		LoopbackDevice device = new("lab> ");
		_ = device.Respond("one", "1").Respond("two", "2");
		await using IDeviceTransport transport = await OpenAsync(device);
		_ = await ReadUntilAsync(transport, static text => text.EndsWith("> ", StringComparison.Ordinal));

		await transport.WriteAsync("o", Ct);
		await transport.WriteAsync("ne", Ct);
		await transport.WriteAsync("\ntwo\n", Ct);
		string text = await ReadUntilAsync(transport, static text => text.EndsWith("2\r\nlab> ", StringComparison.Ordinal));

		Assert.Equal("one\r\n1\r\nlab> two\r\n2\r\nlab> ", text);
		Assert.Equal(["one", "two"], device.Commands);
	}

	[Fact]
	public async Task AShell_AnswersTheLogoutCommand_WithLogout_AndEndsTheConnection()
	{
		LoopbackDevice device = new("lab> ");
		await using IDeviceTransport transport = await OpenAsync(device);
		_ = await ReadUntilAsync(transport, static text => text.EndsWith("> ", StringComparison.Ordinal));

		await transport.WriteAsync("exit\n", Ct);
		string text = await ReadUntilAsync(transport, static text => text.EndsWith("logout\r\n", StringComparison.Ordinal));

		Assert.Equal("exit\r\nlogout\r\n", text);
		Assert.True(await PollAsync(() => !transport.IsAlive));
		Assert.True(await PollAsync(() => device.OpenConnections == 0));
	}

	[Fact]
	public async Task AShell_SpeaksTheEncodingOfTheRequest()
	{
		LoopbackDevice device = new("lab> ");
		_ = device.Respond("café", "crème");
		await using IDeviceTransport transport = await OpenAsync(device, Request(Encoding.Latin1));
		_ = await ReadUntilAsync(transport, static text => text.EndsWith("> ", StringComparison.Ordinal));

		await transport.WriteAsync("café\n", Ct);
		string text = await ReadUntilAsync(transport, static text => text.EndsWith("> ", StringComparison.Ordinal));

		Assert.Equal("café\r\ncrème\r\nlab> ", text);
		Assert.Equal(["café"], device.Commands);
	}

	[Fact]
	public async Task Respond_ForTheSameCommandAgain_ReplacesTheOutput()
	{
		LoopbackDevice device = new("lab> ");
		_ = device.Respond("show clock", "first").Respond("show clock", "second");
		await using IDeviceTransport transport = await OpenAsync(device);
		_ = await ReadUntilAsync(transport, static text => text.EndsWith("> ", StringComparison.Ordinal));

		await transport.WriteAsync("show clock\n", Ct);
		string text = await ReadUntilAsync(transport, static text => text.EndsWith("> ", StringComparison.Ordinal));

		Assert.Equal("show clock\r\nsecond\r\nlab> ", text);
	}

	[Fact]
	public async Task ARawWire_PrintsNothing_AnswersNothing_AndRecordsWhatWasWritten()
	{
		LoopbackDevice device = new(prompt: null);
		await using IDeviceTransport transport = await OpenAsync(device);

		await transport.WriteAsync("show version\n", Ct);

		Assert.True(await PollAsync(() => device.Received.Length >= "show version\n".Length));
		Assert.Equal("show version\n", device.Received);
		Assert.Equal(string.Empty, transport.ReadAvailable());
		Assert.Empty(device.Commands);
	}

	[Fact]
	public async Task Send_DeliversTextAndBytesToTheLatestConnection_AndReportsAConnectionThatHasEnded()
	{
		LoopbackDevice device = new(prompt: null);
		await using IDeviceTransport first = await OpenAsync(device);
		await using IDeviceTransport second = await OpenAsync(device);

		Assert.True(device.Send("to the latest "));
		Assert.True(device.Send([0x6F, 0x6E, 0x6C, 0x79]));
		string text = await ReadUntilAsync(second, static text => text.Length >= "to the latest only".Length);

		Assert.Equal("to the latest only", text);
		Assert.Equal(string.Empty, first.ReadAvailable());
		Assert.Equal(2, device.Connections);
		Assert.Equal(2, device.OpenConnections);

		device.Close();

		Assert.True(await PollAsync(() => !second.IsAlive));
		Assert.False(device.Send("too late"));
		Assert.True(first.IsAlive);
	}

	[Fact]
	public async Task Drop_EndsTheLatestConnection_AsAFailureOfTheRead()
	{
		LoopbackDevice device = new(prompt: null);
		await using IDeviceTransport transport = await OpenAsync(device);

		device.Drop();

		Assert.True(await PollAsync(() => !transport.IsAlive));
		Assert.False(await transport.WaitForDataAsync(TimeSpan.FromSeconds(5), Ct));
		Assert.True(await PollAsync(() => device.OpenConnections == 0));
	}

	[Fact]
	public async Task StopReading_MakesTheNextWriteWaitOnceTheWindowIsFull_AndDisposingTheTransportFreesIt()
	{
		LoopbackDevice device = new(prompt: null);
		IDeviceTransport transport = await OpenAsync(device);
		device.StopReading();
		for (int index = 0; index < LoopbackDevice.WINDOW_WRITES; index++)
		{
			await transport.WriteAsync($"write {index}\n", Ct);
		}

		Task blocked = transport.WriteAsync("one too many\n", Ct).AsTask();

		_ = await Assert.ThrowsAsync<TimeoutException>(async () => await blocked.WaitAsync(TimeSpan.FromMilliseconds(300), Ct));
		Assert.Equal(string.Empty, device.Received);

		await transport.DisposeAsync();

		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await blocked);
		Assert.Equal(0, device.OpenConnections);
	}
}
