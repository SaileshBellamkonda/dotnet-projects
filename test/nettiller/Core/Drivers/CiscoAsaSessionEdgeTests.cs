// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the edges of the <c>cisco_asa</c> session that need the internals of the core: the enable that is granted without a question, the paging command that is rejected, and how the base prompt is cut across modes and contexts, which they read from the session.
/// </summary>
/// <remarks>
/// The edges that read nothing of the internals of the core are in the test project of the Cisco package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoAsaSessionEdgeTests
{
	private const string HOST = "ciscoasa";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Privileged access

	/// <summary>
	/// Verifies that an <c>enable</c> that the firewall grants at once, without a question, types no secret.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenEnableIsGrantedWithoutAQuestion_TypesNoSecret()
	{
		// Arrange
		AsaScript device = new(HOST);
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On("enable\n", "enable\r\n" + HOST + "# ");

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);

		// Assert
		Assert.DoesNotContain(TestSessions.SECRET + "\n", transport.Writes);
		Assert.Equal(HOST, session.BasePrompt);
	}

	#endregion

	#region Paging and width

	/// <summary>
	/// Verifies that a paging command that the firewall rejects with an error text does not stop the open.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenThePagingCommandIsRejected_StillOpens()
	{
		// Arrange
		AsaScript device = new(HOST, startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On("terminal pager 0\n", "terminal pager 0\r\nERROR: % Invalid input detected at '^' marker.\r\n" + HOST + "# ");

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);

		// Assert
		Assert.Equal(HOST, session.BasePrompt);
		Assert.Contains("terminal width 511\n", transport.Writes);
	}

	#endregion

	#region Base prompt

	/// <summary>
	/// Verifies where the base prompt is cut: only at a whole <c>(config</c> mode at the end, so a slash, another parenthesis and an unclosed or shorter word stay in the name.
	/// </summary>
	/// <param name="hostname">The host name the firewall prints in its prompt.</param>
	/// <param name="expected">The base prompt.</param>
	[Theory]
	[InlineData("fw(conf1)", "fw(conf1)")]
	[InlineData("fw/pri/act", "fw/pri/act")]
	[InlineData("a(conf", "a(conf")]
	public async Task OpenAsync_WithAHostNameThatHoldsTheCutOrASlash_DerivesTheBasePrompt(string hostname, string expected)
	{
		// Arrange
		AsaScript device = new(hostname, startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);

		// Assert
		Assert.Equal(expected, session.BasePrompt);
	}

	/// <summary>
	/// Verifies the base prompt through a configuration sub-mode and the two context commands: it is the host name, with the context if any, in every mode.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithContextCommandsFromASubMode_KeepsTheBasePromptFreeOfTheMode()
	{
		// Arrange
		AsaScript device = new(HOST, startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
		await session.SendConfigAsync(["interface GigabitEthernet0/0"], new ConfigOptions { ExitConfigMode = false }, Ct);

		// Act
		await session.SendCommandAsync("changeto context ctx1", null, Ct);
		string inContext = session.BasePrompt;
		string contextPrompt = device.Prompt;
		await session.SendCommandAsync("changeto system", null, Ct);

		// Assert
		Assert.Equal("ciscoasa/ctx1(config-if)#", contextPrompt);
		Assert.Equal("ciscoasa/ctx1", inContext);
		Assert.Equal(HOST, session.BasePrompt);
	}

	#endregion
}
