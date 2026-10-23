// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the defaults that decide how a command is sent when the caller sets nothing: the members of <see cref="CommandOptions"/>, the read timeouts and the output limit of <see cref="NetTillerOptions"/> and
/// <see cref="DeviceConnectionOptions"/>, and the normalization of a command by <see cref="DeviceSession.AsTypedLine"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommandOptionDefaultsTests
{
	private readonly ManualTimeProvider _time = new();

	private async Task<DeviceSession> OpenIosAsync(string? enterSequence = null)
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		return await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_ios", _time, enterSequence: enterSequence));
	}

	/// <summary>
	/// Verifies the defaults of a command: it reads to the prompt it finds, normalizes the command, strips the echo and the prompt, and verifies the echo only in the mode where that is the default.
	/// </summary>
	[Fact]
	public void New_CommandOptions_HasTheDocumentedDefaults()
	{
		// Act
		CommandOptions options = new();

		// Assert
		Assert.Null(options.ReplyEndPattern);
		Assert.Null(options.ReadTimeout);
		Assert.False(options.ReadUntilQuiet);
		Assert.Equal(TimeSpan.FromSeconds(2), options.QuietPeriod);
		Assert.True(options.RefreshPrompt);
		Assert.True(options.StripPrompt);
		Assert.True(options.StripCommandEcho);
		Assert.True(options.AppendEnter);
		Assert.Null(options.VerifyCommandEcho);
		Assert.False(options.ParseOutput);
		Assert.Null(options.TemplateName);
		Assert.False(options.ThrowOnParseError);
		Assert.Null(options.MaxBufferedOutputLength);
		Assert.Null(options.FailedWhenContains);
		Assert.False(options.StopOnFailed);
	}

	/// <summary>
	/// Verifies that a dry run is opt-in: a command is sent unless the caller asks for it to be planned, and the same holds for a configuration send.
	/// </summary>
	[Fact]
	public void New_Options_DoNotAskForADryRun()
	{
		// Act
		CommandOptions command = new();
		ConfigOptions config = new();

		// Assert
		Assert.False(command.DryRun);
		Assert.False(config.DryRun);
	}

	/// <summary>
	/// Verifies the defaults of the client options and of the connection options for the read timeouts and the output limit.
	/// </summary>
	[Fact]
	public void New_Options_HaveTheDocumentedReadTimeoutsAndOutputLimit()
	{
		// Act
		NetTillerOptions client = new();
		DeviceConnectionOptions connection = new() { Host = "device.example.com", Port = 22, DeviceType = "cisco_ios", Transport = TransportDescriptor.ForSshLike() };

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(10), client.ReadTimeout);
		Assert.Equal(TimeSpan.FromSeconds(15), client.ConfigReadTimeout);
		Assert.Equal(16_777_216, client.MaxBufferedOutputLength);
		Assert.Equal(TimeSpan.FromSeconds(10), connection.ReadTimeout);
		Assert.Equal(TimeSpan.FromSeconds(15), connection.ConfigReadTimeout);
	}

	/// <summary>
	/// Verifies that a command is written without its trailing white space of any kind, with its leading white space kept, and ends in exactly one Enter key.
	/// </summary>
	/// <param name="command">The command.</param>
	/// <param name="expected">The text that is written.</param>
	[Theory]
	[InlineData("show x", "show x\n")]
	[InlineData("show x  ", "show x\n")]
	[InlineData("show x\t", "show x\n")]
	[InlineData("show x\r\n", "show x\n")]
	[InlineData("show x\n\n", "show x\n")]
	[InlineData("  show x", "  show x\n")]
	[InlineData("show\tx", "show\tx\n")]
	[InlineData("", "\n")]
	[InlineData("   ", "\n")]
	[InlineData("\n", "\n")]
	public async Task AsTypedLine_EndsTheCommandWithOneEnterKey(string command, string expected)
	{
		// Arrange
		await using DeviceSession session = await OpenIosAsync();

		// Act
		string result = session.AsTypedLine(command);

		// Assert
		Assert.Equal(expected, result);
	}

	/// <summary>
	/// Verifies that the Enter key of the connection replaces the line feed.
	/// </summary>
	[Fact]
	public async Task AsTypedLine_WithAnEnterKeyOfTheConnection_UsesIt()
	{
		// Arrange
		await using DeviceSession session = await OpenIosAsync(enterSequence: "\r");

		// Act
		string result = session.AsTypedLine("show x  ");

		// Assert
		Assert.Equal("show x\r", result);
	}

	/// <summary>
	/// Verifies that no command is refused.
	/// </summary>
	[Fact]
	public async Task AsTypedLine_WithoutACommand_ThrowsArgumentNullException()
	{
		// Arrange
		await using DeviceSession session = await OpenIosAsync();

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => session.AsTypedLine(null!));

		// Assert
		Assert.Equal("command", failure.ParamName);
	}
}
