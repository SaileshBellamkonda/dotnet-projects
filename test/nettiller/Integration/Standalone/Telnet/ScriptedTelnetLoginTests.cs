// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T1: the Telnet analog of <c>ScriptedCommandTests</c> and <c>ScriptedSessionSafetyTests</c>, over a real
/// <see cref="ScriptedTelnetServer"/>: the in-band login exchange completing across several driver families,
/// elevation to enable mode, refused credentials, <see cref="TelnetOptions.Allow"/> gating every public API
/// entry point before a socket is opened, the unconditional file-transfer refusal, session-log safety, and the
/// per-device concurrency gate. Configuration mode and connection-close behaviour are covered by
/// <c>ScriptedTelnetCommandTests</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ScriptedTelnetLoginTests
{
	private const int TIMEOUT_MILLISECONDS = 120_000;

	#region Successful login across device families

	/// <summary>Verifies that <c>cisco_ios</c> over Telnet completes the in-band login exchange and returns the device's show output.</summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_CiscoIosTelnet_CompletesLoginAndReturnsTheShowOutput()
	{
		// Arrange
		using ScriptedTelnetRig rig = ScriptedTelnetRig.Start("cisco_ios");
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: limit.Token);

		// Assert
		Assert.Contains(rig.Scenario.ShowExpected, result.Output, StringComparison.Ordinal);
		Assert.DoesNotContain(rig.Scenario.ShowCommand, result.Output, StringComparison.Ordinal);
		Assert.Single(rig.Server.Logins);
		Assert.Equal(ScriptedCredentials.USER, rig.Server.Logins[0]);
	}

	/// <summary>
	/// Verifies that <c>huawei</c> over Telnet completes login through the linear login of its description (a different code
	/// path from the base driver's poll-and-nudge loop that every other family here exercises) and returns the device's show output.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_HuaweiTelnet_CompletesLoginAndReturnsTheShowOutput()
	{
		// Arrange
		using ScriptedTelnetRig rig = ScriptedTelnetRig.Start("huawei");
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: limit.Token);

		// Assert
		Assert.Contains(rig.Scenario.ShowExpected, result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that <c>generic</c> over Telnet (<c>TerminalServerDriver</c>) skips the login exchange entirely (it reads
	/// and writes nothing) yet still reaches a usable session: the server records no
	/// login at all, and the client's first command still gets a real answer.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_GenericTelnet_SkipsLoginButStillReturnsTheShowOutput()
	{
		// Arrange
		using ScriptedTelnetRig rig = ScriptedTelnetRig.Start(
			"generic",
			serverOptions: new ScriptedTelnetServerOptions { LoginMode = ScriptedTelnetLoginMode.None },
			withSecret: false);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: limit.Token);

		// Assert
		Assert.Contains(rig.Scenario.ShowExpected, result.Output, StringComparison.Ordinal);
		Assert.Empty(rig.Server.Logins);
	}

	/// <summary>Verifies that <c>arista_eos</c> over Telnet completes login and returns the device's show output.</summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_AristaEosTelnet_CompletesLoginAndReturnsTheShowOutput()
	{
		// Arrange
		using ScriptedTelnetRig rig = ScriptedTelnetRig.Start("arista_eos");
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: limit.Token);

		// Assert
		Assert.Contains(rig.Scenario.ShowExpected, result.Output, StringComparison.Ordinal);
	}

	/// <summary>Verifies that <c>juniper_junos</c> over Telnet (no enable mode) completes login and returns the device's show output.</summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_JuniperJunosTelnet_CompletesLoginAndReturnsTheShowOutput()
	{
		// Arrange
		using ScriptedTelnetRig rig = ScriptedTelnetRig.Start("juniper_junos", withSecret: false);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: limit.Token);

		// Assert
		Assert.Contains(rig.Scenario.ShowExpected, result.Output, StringComparison.Ordinal);
	}

	#endregion

	#region Enable mode

	/// <summary>
	/// Verifies that a client configured with the enable secret elevates to privileged mode on connect over Telnet (the prompt changes
	/// from the user prompt to the privileged prompt), mirroring <c>ScriptedCommandTests.SendCommandAsync_WithASecret_ElevatesTheSession</c>
	/// for the SSH suite.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WithASecret_ElevatesToEnableModeOverTelnet()
	{
		// Arrange
		using ScriptedTelnetRig rig = ScriptedTelnetRig.Start("cisco_ios", withSecret: true);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: limit.Token);

		// Assert
		Assert.EndsWith(rig.Scenario.PromptAfterEnable, result.Prompt, StringComparison.Ordinal);
	}

	#endregion

	#region Refused connections

	/// <summary>
	/// Verifies that a wrong password is refused with <see cref="DeviceAuthenticationException"/>, that the server recorded exactly one
	/// password attempt, and that the wrong attempt never reached a device: no login was recorded and no simulated device was created
	/// (the server only attaches a device after a successful login).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WithAWrongPassword_ThrowsDeviceAuthenticationExceptionAndNeverReachesADevice()
	{
		// Arrange
		const string WRONG = "definitely-not-the-password";
		using ScriptedTelnetRig rig = ScriptedTelnetRig.Start("cisco_ios", configure: options => options.Password = WRONG);
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			() => rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: testToken));

		// Assert
		Assert.DoesNotContain(WRONG, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(ScriptedCredentials.PASSWORD, failure.Message, StringComparison.Ordinal);
		Assert.Equal(1, rig.Server.PasswordAttempts);
		Assert.Empty(rig.Server.Logins);
		Assert.Empty(rig.Server.Devices);
	}

	/// <summary>
	/// Verifies that <see cref="TelnetOptions.Allow"/> left <see langword="false"/> refuses a call over Telnet with
	/// <see cref="DeviceUnsupportedException"/> before any socket is opened: the server listens throughout and never accepts a connection.
	/// Closes the loop the unit-level guarantees of <c>NetTillerTelnetRejectionTests</c> and <c>DeviceConnectionBuilderTelnetTests</c> make,
	/// against a real listening socket, the way <c>ScriptedSessionSafetyTests.SendCommandAsync_WithADeviceTypeThatAcceptsALoginDialogOnly_IsRefusedBeforeConnecting</c>
	/// does for the SSH suite.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WithAllowTelnetFalse_IsRefusedBeforeAnySocketIsOpened()
	{
		// Arrange
		using ScriptedTelnetRig rig = ScriptedTelnetRig.Start("cisco_ios", allowTelnet: false);
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		DeviceUnsupportedException sendFailure = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: testToken));

		// Assert
		Assert.Contains("Telnet", sendFailure.Message, StringComparison.Ordinal);
		Assert.Equal(0, rig.Server.AcceptedSessions);
	}

	/// <summary>
	/// Verifies the same <see cref="TelnetOptions.Allow"/> refusal on every other public entry point that can reach a device
	/// (<see cref="INetTillerClient.TestConnectionAsync"/>, <see cref="INetTillerClient.ExecuteAsync{T}"/>), not just
	/// <see cref="INetTillerClient.SendCommandAsync"/>, still without ever accepting a connection.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task TestConnectionAsyncAndExecuteAsync_WithAllowTelnetFalse_AreAlsoRefusedBeforeConnecting()
	{
		// Arrange
		using ScriptedTelnetRig rig = ScriptedTelnetRig.Start("cisco_ios", allowTelnet: false);
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TestConnectionAsync(rig.Target, testToken));
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.ExecuteAsync(rig.Target, static (_, _) => Task.FromResult(1), testToken));

		// Assert
		Assert.Equal(0, rig.Server.AcceptedSessions);
	}

	#endregion

	#region Concurrency / the per-device gate

	/// <summary>
	/// Verifies that two sequential connections to the same simulated device both succeed, proving the per-<c>host:port</c> session slot
	/// (<see cref="NetTillerOptions.MaxConcurrentSessionsPerDevice"/>) is correctly acquired and released for Telnet exactly as it is for
	/// SSH: the second connection is a fresh accepted socket, not a reused one.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_TwoSequentialConnections_BothSucceedAndEachOpensItsOwnSocket()
	{
		// Arrange
		using ScriptedTelnetRig rig = ScriptedTelnetRig.Start("cisco_ios");
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		CommandResult first = await rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: limit.Token);
		CommandResult second = await rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: limit.Token);

		// Assert
		Assert.Contains(rig.Scenario.ShowExpected, first.Output, StringComparison.Ordinal);
		Assert.Contains(rig.Scenario.ShowExpected, second.Output, StringComparison.Ordinal);
		Assert.Equal(2, rig.Server.AcceptedSessions);
		Assert.Equal(2, rig.Server.Logins.Count);
	}

	#endregion
}
