// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the edges of the PAN-OS session setup: the answers a setup command needs, the texts of a firewall that is still starting, the unregistered device types and
/// the default error pattern.
/// </summary>
/// <remarks>
/// The reply of a setup command is replaced by the text under test, with its echo and the prompt, so a failure is a verdict on the text and never a read timeout of the harness.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PaloAltoPanosSetupEdgeTests
{
	private const string PROMPT = "admin@PA-VM> ";

	private static readonly TimeSpan _matchTimeout = TimeSpan.FromSeconds(1);

	private readonly ManualTimeProvider _time = new();

	#region Setup commands

	/// <summary>
	/// Verifies that a setup command that the device answers with an error text still lets the open succeed.
	/// </summary>
	/// <param name="command">The setup command.</param>
	[Theory]
	[InlineData("set cli scripting-mode on")]
	[InlineData("set cli pager off")]
	[InlineData("set cli terminal width 500")]
	public async Task OpenAsync_WhenASetupCommandIsAnsweredWithAnErrorText_StillOpens(string command)
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On(command + "\n", command + "\r\nInvalid syntax.\r\n" + PROMPT);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Assert
		Assert.Contains(command + "\n", transport.Writes);
		Assert.Equal("admin@PA-VM", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a setup command that is not echoed back, whether the device stays silent or prints only its prompt, fails the open on the read timeout after about twenty seconds.
	/// </summary>
	/// <param name="command">The setup command.</param>
	/// <param name="reply">What the device prints in answer.</param>
	[Theory]
	[InlineData("set cli scripting-mode on", "")]
	[InlineData("set cli scripting-mode on", PROMPT)]
	[InlineData("set cli pager off", "")]
	[InlineData("set cli pager off", PROMPT)]
	[InlineData("set cli terminal width 500", "")]
	[InlineData("set cli terminal width 500", PROMPT)]
	public async Task OpenAsync_WhenASetupCommandIsNotEchoed_ThrowsDeviceReadTimeoutException(string command, string reply)
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On(command + "\n", reply);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Assert
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => open);
		Assert.Equal(NetTillerFailureKind.ReadTimeout, exception.FailureKind);
		Assert.True(exception.IsRetriable);
		Assert.InRange(_time.Elapsed, TimeSpan.FromSeconds(19), TimeSpan.FromSeconds(23));
	}

	#endregion

	#region Starting up

	/// <summary>
	/// Verifies that a firewall that answers the login with the text of one that is still starting, and closes the session, fails the open at once with a retriable connection failure that says so.
	/// </summary>
	/// <param name="text">What the device prints in place of its first prompt.</param>
	[Theory]
	[InlineData("Cannot connect to management server\r\n")]
	[InlineData("Forced session timeout from management server\r\n")]
	[InlineData("Server timeout : Session timed out\r\nForced session timeout from management server\r\n")]
	[InlineData("Cannot connect to management server\r\nServer timeout : Session timed out\r\nCannot connect to management server\r\n")]
	public async Task OpenAsync_WhenTheFirewallIsStillStarting_ThrowsARetriableConnectionFailure(string text)
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time, PROMPT);
		transport.Responder = _ =>
		{
			transport.Close();
			return [new ScriptChunk("\r\n" + text)];
		};

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Assert
		DeviceConnectionException exception = await Assert.ThrowsAsync<DeviceConnectionException>(() => open);
		Assert.True(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, exception.DeviceStateImpact);
		Assert.Contains("still starting", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("management server", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(transport.Writes, static write => write.StartsWith("set cli", StringComparison.Ordinal));
		Assert.True(_time.Elapsed < TimeSpan.FromSeconds(1));
	}

	/// <summary>
	/// Verifies that the same text in the output of a command, after the first prompt, is data.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenAnOutputHoldsTheStartingUpText_ReturnsIt()
	{
		// Arrange
		PanosScript device = new();
		device.ShowOutputs["show log system"] = ["Cannot connect to management server"];
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", device.Attach(_time), _time);

		// Act
		CommandResult result = await session.SendCommandAsync("show log system", null, TestSessions.Token);

		// Assert
		Assert.Equal("Cannot connect to management server", result.Output);
	}

	/// <summary>
	/// Verifies that a starting-up pattern that is no regular expression is reported for the member that holds it.
	/// </summary>
	[Fact]
	public void Validate_WithABrokenStartingUpPattern_NamesTheMember()
	{
		// Arrange
		PlatformDescriptor descriptor = AllDrivers.Registry.Resolve("paloalto_panos").Platform;

		// Act
		IReadOnlyList<PlatformViolation> violations = (descriptor with { Prompt = descriptor.Prompt with { StartingUpPattern = "(" } }).Validate();

		// Assert
		Assert.Equal("Prompt.StartingUpPattern", Assert.Single(violations).Path);
	}

	#endregion

	#region Device types

	/// <summary>
	/// Verifies that the short names of the platform are not registered: they are unsupported device types that are not retriable and leave the device untouched.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("paloalto")]
	[InlineData("panos")]
	public void Resolve_WithAnUnregisteredPanosDeviceType_ThrowsDeviceUnsupportedException(string deviceType)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		DeviceUnsupportedException exception = Assert.Throws<DeviceUnsupportedException>(() => registry.Resolve(deviceType));

		// Assert
		Assert.Equal(NetTillerFailureKind.Unsupported, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, exception.DeviceStateImpact);
	}

	#endregion

	#region Error pattern

	/// <summary>
	/// Verifies the lines the default error pattern of the PAN-OS driver matches: the invalid-syntax and unknown-command texts at the start of a line after optional blanks, and no other text
	/// that looks like a failure.
	/// </summary>
	/// <param name="text">The reply.</param>
	/// <param name="expected">Whether the pattern matches it.</param>
	[Theory]
	[InlineData("Invalid syntax\r\n", true)]
	[InlineData("Invalid syntax.\r\n", true)]
	[InlineData("Unknown command: foo\r\n", true)]
	[InlineData("Unknown command foo\r\n", true)]
	[InlineData("  Invalid syntax.\r\n", true)]
	[InlineData("Invalid syntaxes\r\n", false)]
	[InlineData("Config reverted\r\n", false)]
	[InlineData("Validation Error:\r\n", false)]
	[InlineData("Server error\r\n", false)]
	[InlineData("Commit failed\r\n", false)]
	[InlineData("x Invalid syntax.\r\n", false)]
	[InlineData("invalid syntax.\r\n", false)]
	[InlineData("unknown command: foo\r\n", false)]
	public void DefaultErrorPattern_WithAReply_MatchesOnlyThePanosRejections(string text, bool expected)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("paloalto_panos");
		Regex pattern = new(driver.DefaultErrorPattern, RegexOptions.Multiline, _matchTimeout);

		// Act
		bool matched = pattern.IsMatch(text);

		// Assert
		Assert.Equal(expected, matched);
	}

	#endregion
}
