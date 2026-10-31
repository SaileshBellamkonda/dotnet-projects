// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the edges of the <c>cisco_asa</c> session: what decides the privileged access, how the width step and the paging step fail, how the base prompt is cut across modes and
/// contexts, which commands switch the context, and what the close writes in each state.
/// </summary>
/// <remarks>
/// The tests that read the base prompt that the session found are in the test project of the core.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoAsaSessionBehaviourTests
{
	private const string HOST = "ciscoasa";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>Gets the state of the session at the close and the commands the close writes.</summary>
	public static TheoryData<string, string[]> CloseCommands => new()
	{
		{ "privileged", ["exit\n"] },
		{ "configuration", ["end\n", "exit\n"] },
		{ "context", ["exit\n"] },
	};

	#region Privileged access

	/// <summary>
	/// Verifies that without a secret the login dialogue runs even when the prompt is already the privileged one.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithoutASecretOnAPrivilegedPrompt_StillSendsLogin()
	{
		// Arrange
		AsaScript device = new(HOST, loginUser: "netops", loginPassword: TestSessions.PASSWORD, startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_asa", _time, secret: null));

		// Assert
		Assert.Contains("login\n", transport.Writes);
		Assert.DoesNotContain("enable\n", transport.Writes);
		Assert.True(device.Privileged);
	}

	/// <summary>
	/// Verifies that an empty secret is the same as none: the login dialogue runs and no <c>enable</c> is written.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithAnEmptySecret_RunsTheLoginDialogueInsteadOfEnable()
	{
		// Arrange
		AsaScript device = new(HOST, loginUser: "netops", loginPassword: TestSessions.PASSWORD);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_asa", _time, secret: string.Empty));

		// Assert
		Assert.Contains("login\n", transport.Writes);
		Assert.DoesNotContain("enable\n", transport.Writes);
		Assert.True(device.Privileged);
	}

	/// <summary>
	/// Verifies that an <c>enable</c> that gets no reply fails the open on the read timeout, which is retriable and leaves the state of the device unknown.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenEnableGetsNoReply_ThrowsDeviceReadTimeoutException()
	{
		// Arrange
		AsaScript device = new(HOST);
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On("enable\n", string.Empty);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("cisco_asa", transport, _time);

		// Assert
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => open);
		Assert.Equal(NetTillerFailureKind.ReadTimeout, exception.FailureKind);
		Assert.True(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that the question for the secret is waited for as long as the read timeout of the session: a question after nine seconds is answered.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheSecretQuestionComesAfterNineSeconds_Opens()
	{
		// Arrange
		AsaScript device = new(HOST);
		ScriptedDeviceTransport transport = AttachWithSlowEnable(device, TimeSpan.FromSeconds(9));

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);

		// Assert
		Assert.True(device.Privileged);
	}

	#endregion

	#region Paging and width

	/// <summary>
	/// Verifies that a paging command that gets no reply fails the open on the read timeout.
	/// </summary>
	/// <param name="command">The command that gets no reply.</param>
	[Theory]
	[InlineData("terminal pager 0")]
	public async Task OpenAsync_WhenAPreparationCommandGetsNoReply_ThrowsDeviceReadTimeoutException(string command)
	{
		// Arrange
		AsaScript device = new(HOST, startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On(command + "\n", string.Empty);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("cisco_asa", transport, _time);

		// Assert
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => open);
		Assert.Equal(NetTillerFailureKind.ReadTimeout, exception.FailureKind);
		Assert.True(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that the width step is given up quietly when the firewall refuses configuration mode, and that the step is not counted as configuration lines sent.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenConfigurationModeIsRefused_OpensWithNoConfigurationLinesSent()
	{
		// Arrange
		AsaScript device = new(HOST, startPrivileged: true) { RefuseConfigMode = true };
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);

		// Assert
		Assert.DoesNotContain("terminal width 511\n", transport.Writes);
		Assert.Equal(0, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies that a width command that the firewall rejects with an error text leaves the open successful and the lines sent at zero.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheWidthCommandIsRejected_OpensWithNoConfigurationLinesSent()
	{
		// Arrange
		AsaScript device = new(HOST, startPrivileged: true) { RejectTerminalWidth = true };
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);

		// Assert
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that a width command, and the <c>end</c> that leaves configuration mode after it, that get no reply fail the open on the read timeout.
	/// </summary>
	/// <param name="command">The command that gets no reply.</param>
	[Theory]
	[InlineData("terminal width 511")]
	[InlineData("end")]
	public async Task OpenAsync_WhenAWidthStepCommandGetsNoReply_ThrowsDeviceReadTimeoutException(string command)
	{
		// Arrange
		AsaScript device = new(HOST, startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On(command + "\n", string.Empty);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("cisco_asa", transport, _time);

		// Assert
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => open);
		Assert.Equal(NetTillerFailureKind.ReadTimeout, exception.FailureKind);
		Assert.True(exception.IsRetriable);
	}

	#endregion

	#region Context commands

	/// <summary>
	/// Verifies which commands switch the context: <c>changeto</c> followed by at least one blank or tab, after any blanks or tabs, in lower case. The switch is written alone and followed
	/// by the Enter that finds the base prompt; every other command gets the Enter first.
	/// </summary>
	/// <param name="command">The command.</param>
	/// <param name="isASwitch">Whether the command is a context switch.</param>
	[Theory]
	[InlineData("changeto context ctx1", true)]
	[InlineData("changeto system", true)]
	[InlineData("\tchangeto system", true)]
	[InlineData("  changeto system", true)]
	[InlineData("changeto  context ctx1", true)]
	[InlineData("changeto context", true)]
	[InlineData("changeto ", true)]
	[InlineData("changeto", false)]
	[InlineData("CHANGETO system", false)]
	[InlineData("changetoo x", false)]
	[InlineData("show running-config | include changeto context", false)]
	[InlineData("no changeto context ctx1", false)]
	public async Task SendCommandAsync_WithACommand_TreatsOnlyTheChangeToFormAsAContextSwitch(string command, bool isASwitch)
	{
		// Arrange
		AsaScript device = new(HOST, startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.SendCommandAsync(command, null, Ct);

		// Assert
		string[] writes = [.. transport.Writes.Skip(writesAfterOpen)];
		Assert.Equal(isASwitch, writes[0] != "\n");
	}

	#endregion

	#region Close

	/// <summary>
	/// Verifies the commands the close writes in each state: <c>exit</c> alone in the privileged mode and in a context, and <c>end</c> before <c>exit</c> in configuration mode.
	/// </summary>
	/// <param name="state">The state the session is in: <c>privileged</c>, <c>configuration</c> or <c>context</c>.</param>
	/// <param name="expected">The commands the close writes.</param>
	[Theory]
	[MemberData(nameof(CloseCommands))]
	public async Task DisposeAsync_InEachState_WritesTheCommandsOfThatState(string state, string[] expected)
	{
		// Arrange
		AsaScript device = new(HOST, startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
		if (state == "configuration")
		{
			await session.EnterConfigModeAsync(null, Ct);
		}
		else if (state == "context")
		{
			await session.SendCommandAsync("changeto context ctx1", null, Ct);
		}

		int writesBeforeClose = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(expected, transport.Writes.Skip(writesBeforeClose).Where(static write => write != "\n"));
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
	}

	#endregion

	#region Device types

	/// <summary>
	/// Verifies that the Telnet form and the aliases of the platform are not registered: they are unsupported device types that are not retriable and leave the device untouched.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("cisco_asa_telnet")]
	[InlineData("asa")]
	[InlineData("cisco_fwsm")]
	public void Resolve_WithAnUnregisteredAsaDeviceType_ThrowsDeviceUnsupportedException(string deviceType)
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

	/// <summary>Plays a firewall that draws the question for the enable secret a while after the command.</summary>
	/// <param name="device">The scripted firewall.</param>
	/// <param name="delay">The time between the command and the question.</param>
	/// <returns>The transport.</returns>
	private ScriptedDeviceTransport AttachWithSlowEnable(AsaScript device, TimeSpan delay)
	{
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?> scripted = transport.Responder!;
		transport.Responder = data => data == "enable\n" ? scripted(data)?.Select(chunk => chunk with { Delay = delay }).ToList() : scripted(data);
		return transport;
	}
}
