// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the input validation of <see cref="DeviceSession"/>: control characters in commands and negative timeouts are refused before anything is sent.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionInputValidationTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport, CiscoIosScript Device)> OpenIosAsync()
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_ios", _time));
		return (session, transport, device);
	}

	#region Commands

	/// <summary>
	/// Verifies that a command with an embedded line break, NUL, or another control character is refused with an <see cref="ArgumentException"/> before
	/// anything is written, that the message does not quote the command, and that the refusal leaves the shell state known (nothing was sent).
	/// </summary>
	/// <param name="command">The rejected command.</param>
	[Theory]
	[InlineData("show version\nreload")]
	[InlineData("show version\r\nreload")]
	[InlineData("show version\rreload")]
	[InlineData("show version\0reload")]
	[InlineData("show version\u001breload")]
	[InlineData("show version\u0003reload")]
	[InlineData("show version\u007freload")]
	[InlineData("show version\u0085reload")]
	[InlineData("\u0003")]
	public async Task SendCommandAsync_WithControlCharacters_ThrowsBeforeWriting(string command)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		int writesBefore = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => session.SendCommandAsync(command, null, Ct));
		session.NoteOperationFailure(exception);

		// Assert
		Assert.Equal("command", exception.ParamName);
		Assert.DoesNotContain("reload", exception.Message, StringComparison.Ordinal);
		Assert.Equal(writesBefore, transport.Writes.Count);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies what stays allowed: a plain command, a trailing line break (the Enter key of a command sent with normalization off), and a tab.
	/// </summary>
	/// <param name="command">The accepted command.</param>
	/// <param name="normalize">Whether the command is normalized.</param>
	/// <param name="expectedWrite">The text the device receives.</param>
	[Theory]
	[InlineData("show clock", true, "show clock\n")]
	[InlineData("show clock\r\n", true, "show clock\n")]
	[InlineData("show clock\n", false, "show clock\n")]
	[InlineData("show\tclock", true, "show\tclock\n")]
	public async Task SendCommandAsync_WithAPrintableSingleLine_IsSent(string command, bool normalize, string expectedWrite)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];

		// Act
		CommandResult result = await session.SendCommandAsync(command, new CommandOptions { AppendEnter = normalize, VerifyCommandEcho = false }, Ct);

		// Assert
		Assert.Contains(expectedWrite, transport.Writes);
		Assert.NotNull(result);
	}

	/// <summary>
	/// Verifies that a command that is only an Enter key (the drivers send one to answer a prompt) is not refused.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithOnlyALineBreak_IsSent()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		int writesBefore = transport.Writes.Count;

		// Act (without prompt detection, which writes an Enter key of its own)
		await session.SendCommandAsync("\r\n", new CommandOptions { RefreshPrompt = false }, Ct);

		// Assert
		Assert.Equal(writesBefore + 1, transport.Writes.Count);
		Assert.Equal("\n", transport.Writes[^1]);
	}

	/// <summary>
	/// Verifies that expect patterns are not restricted: they are matched against output and never written to the device.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithALineBreakInTheReplyEndPattern_IsAccepted()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];

		// Act
		CommandResult result = await session.SendCommandAsync("show clock", new CommandOptions { ReplyEndPattern = "UTC\r?\nrouter#" }, Ct);

		// Assert
		Assert.Contains("12:00:00 UTC", result.Output, StringComparison.Ordinal);
	}

	#endregion

	#region Timeouts

	/// <summary>
	/// Verifies that a negative pattern-read timeout is refused instead of waiting forever.
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WithANegativeTimeout_ThrowsArgumentOutOfRangeException()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenIosAsync();
		await using DeviceSession scope = session;

		// Act & Assert
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => session.ReadUntilPatternAsync("never-arrives", TimeSpan.FromSeconds(-1), cancellationToken: Ct));
	}

	/// <summary>
	/// Verifies that negative timeouts and quiet periods of a timing read are refused instead of failing the read at once.
	/// </summary>
	[Fact]
	public async Task ReadChannelTimingAsync_WithNegativeTimes_ThrowsArgumentOutOfRangeException()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenIosAsync();
		await using DeviceSession scope = session;

		// Act & Assert
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => session.ReadChannelTimingAsync(readTimeout: TimeSpan.FromSeconds(-1), cancellationToken: Ct));
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => session.ReadChannelTimingAsync(lastRead: TimeSpan.FromMilliseconds(-1), cancellationToken: Ct));
	}

	/// <summary>
	/// Verifies that the command options refuse negative times at assignment (also through a <c>with</c> expression) and still accept zero, which
	/// waits without a limit.
	/// </summary>
	[Fact]
	public void CommandOptions_WithNegativeTimes_AreRejectedAndZeroIsAccepted()
	{
		// Act
		CommandOptions unlimited = new() { ReadTimeout = TimeSpan.Zero, QuietPeriod = TimeSpan.Zero };

		// Assert
		Assert.Equal(TimeSpan.Zero, unlimited.ReadTimeout);
		Assert.Throws<ArgumentOutOfRangeException>(() => new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(-1) });
		Assert.Throws<ArgumentOutOfRangeException>(() => new CommandOptions { ReadTimeout = Timeout.InfiniteTimeSpan });
		Assert.Throws<ArgumentOutOfRangeException>(() => new CommandOptions { QuietPeriod = TimeSpan.FromSeconds(-1) });
		Assert.Throws<ArgumentOutOfRangeException>(() => unlimited with { ReadTimeout = TimeSpan.FromMilliseconds(-1) });
	}

	/// <summary>
	/// Verifies that the connection options refuse negative read timeouts (and a negative override) and accept zero.
	/// </summary>
	/// <param name="property">The property under test.</param>
	[Theory]
	[InlineData("ReadTimeout")]
	[InlineData("ConfigReadTimeout")]
	[InlineData("ReadTimeoutOverride")]
	public void DeviceConnectionOptions_WithNegativeReadTimeouts_AreRejectedAndZeroIsAccepted(string property)
	{
		// Arrange
		TimeSpan negative = TimeSpan.FromSeconds(-1);
		DeviceConnectionOptions Build(TimeSpan value) => property switch
		{
			"ReadTimeout" => new DeviceConnectionOptions { Host = "h", Port = 22, DeviceType = "generic", Transport = TransportDescriptor.ForSshLike(), ReadTimeout = value },
			"ConfigReadTimeout" => new DeviceConnectionOptions { Host = "h", Port = 22, DeviceType = "generic", Transport = TransportDescriptor.ForSshLike(), ConfigReadTimeout = value },
			_ => new DeviceConnectionOptions { Host = "h", Port = 22, DeviceType = "generic", Transport = TransportDescriptor.ForSshLike(), ReadTimeoutOverride = value },
		};

		// Act
		DeviceConnectionOptions zero = Build(TimeSpan.Zero);

		// Assert
		Assert.NotNull(zero);
		Assert.Throws<ArgumentOutOfRangeException>(() => Build(negative));
	}

	#endregion

	/// <summary>
	/// Verifies that the quiet-period send applies the same rule.
	/// </summary>
	[Fact]
	public async Task SendCommandTimingAsync_WithAnEmbeddedLineBreak_ThrowsBeforeWriting()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		int writesBefore = transport.Writes.Count;

		// Act
		await Assert.ThrowsAsync<ArgumentException>(() => session.SendCommandAsync("show version\nreload", new CommandOptions { ReadUntilQuiet = true }, Ct));

		// Assert
		Assert.Equal(writesBefore, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that the rule is enforced by the engine itself, so a driver that reaches the device through its hooks (the line it writes through the context) is checked too.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ThroughTheDriver_WithAnEmbeddedLineBreak_Throws()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenIosAsync();
		await using DeviceSession scope = session;

		// Act & Assert
		await Assert.ThrowsAsync<ArgumentException>(() => session.RunDriverAsync(
			async (context, token) =>
			{
				await context.WriteLineAsync("show version\nreload", token);
				return string.Empty;
			},
			Ct));
	}
}
