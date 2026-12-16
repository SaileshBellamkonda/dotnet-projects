// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

public partial class FortinetSessionTests
{
	#region Commands of the global scope

	private const string PHYSICAL_COMMAND = "get system interface physical port1";

	private const string NIC_COMMAND = "diagnose hardware deviceinfo nic port1";

	/// <summary>
	/// Verifies that on a unit with virtual domains a command about the hardware of a port is typed inside <c>config global</c>, returns the answer of the unit, and leaves the session at the top level.
	/// </summary>
	/// <param name="command">The command.</param>
	/// <param name="quiet">Whether the command is read until the output goes quiet instead of up to the prompt.</param>
	[Theory]
	[InlineData(PHYSICAL_COMMAND, false)]
	[InlineData(NIC_COMMAND, false)]
	[InlineData(PHYSICAL_COMMAND, true)]
	public async Task SendCommandAsync_OfAPortCommandWithVirtualDomains_RunsInTheGlobalScopeAndLeavesIt(string command, bool quiet)
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true);
		device.ShowOutputs[command] = ["port1 status: up"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int writesBefore = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync(command, new CommandOptions { ReadUntilQuiet = quiet }, TestSessions.Token);

		// Assert
		Assert.Equal(["config global\n", command + "\n", "end\n"], CommandsOf(transport.Writes.Skip(writesBefore)));
		Assert.Contains("port1 status: up", result.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("Command fail", result.Output, StringComparison.Ordinal);
		Assert.False(device.InBlock);
	}

	/// <summary>
	/// Verifies that on a unit without virtual domains the port commands are typed as they are.
	/// </summary>
	/// <param name="command">The command.</param>
	[Theory]
	[InlineData(PHYSICAL_COMMAND)]
	[InlineData(NIC_COMMAND)]
	public async Task SendCommandAsync_OfAPortCommandWithoutVirtualDomains_IsTypedAsItIs(string command)
	{
		// Arrange
		FortinetScript device = new();
		device.ShowOutputs[command] = ["port1 status: up"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int writesBefore = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync(command, cancellationToken: TestSessions.Token);

		// Assert
		Assert.Equal([command + "\n"], CommandsOf(transport.Writes.Skip(writesBefore)));
		Assert.Contains("port1 status: up", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a caller that entered the global scope itself stays in it: the session adds no scope line of its own.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_OfAPortCommandInTheScopeOfTheCaller_AddsNoScopeLine()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true);
		device.ShowOutputs[PHYSICAL_COMMAND] = ["port1 status: up"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		_ = await session.SendCommandAsync("config global", cancellationToken: TestSessions.Token);
		int writesBefore = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync(PHYSICAL_COMMAND, cancellationToken: TestSessions.Token);

		// Assert
		Assert.Equal([PHYSICAL_COMMAND + "\n"], CommandsOf(transport.Writes.Skip(writesBefore)));
		Assert.Contains("port1 status: up", result.Output, StringComparison.Ordinal);
		Assert.True(device.InBlock);
	}

	/// <summary>
	/// Verifies that a command that fails with the shell back at its prompt does not leave the session in the global scope.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenAPortCommandStopsAtAQuestion_LeavesTheGlobalScope()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On(PHYSICAL_COMMAND + "\n", PHYSICAL_COMMAND + "\r\nDo you want to continue? (y/n)");
		transport.On("\u0003", "\r\nFGT-01 (global) # ");
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int writesBefore = transport.Writes.Count;

		// Act
		Task<CommandResult> send = session.SendCommandAsync(PHYSICAL_COMMAND, cancellationToken: TestSessions.Token);

		// Assert
		_ = await Assert.ThrowsAsync<DeviceReadException>(() => send);
		Assert.Equal(["config global\n", PHYSICAL_COMMAND + "\n", "\u0003", "end\n"], CommandsOf(transport.Writes.Skip(writesBefore)));
		Assert.False(device.InBlock);
	}

	/// <summary>
	/// Verifies that an account without access to the global scope fails the command before it is typed.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheGlobalScopeIsRefused_SendsNoPortCommand()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true, outputMode: "standard");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		transport.On("config global\n", "config global\r\nUnknown action 0\r\nFGT-01 # ");
		int writesBefore = transport.Writes.Count;

		// Act
		Task<CommandResult> send = session.SendCommandAsync(PHYSICAL_COMMAND, cancellationToken: TestSessions.Token);

		// Assert
		_ = await Assert.ThrowsAsync<DeviceModeException>(() => send);
		Assert.Equal(["config global\n"], CommandsOf(transport.Writes.Skip(writesBefore)));
	}

	/// <summary>
	/// Verifies that a scope change that the unit does not confirm leaves the state of the shell unknown.
	/// </summary>
	/// <param name="line">The scope line that is not answered.</param>
	[Theory]
	[InlineData("config global\n")]
	[InlineData("end\n")]
	public async Task SendCommandAsync_WhenAScopeLineIsNotAnswered_LeavesTheShellStateUnknown(string line)
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true, outputMode: "standard");
		device.ShowOutputs[PHYSICAL_COMMAND] = ["port1 status: up"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		transport.On(line, string.Empty);

		// Act
		Task<CommandResult> send = session.SendCommandAsync(PHYSICAL_COMMAND, cancellationToken: TestSessions.Token);

		// Assert
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => send);
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a command that fails with the shell back at its prompt, on a unit that then does not confirm the way out of the global scope, leaves the state of the shell unknown and reports the failure of the command.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheScopeCannotBeLeftAfterAFailure_ReportsTheFailureAndGivesTheShellUp()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true, outputMode: "standard");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		transport.On(PHYSICAL_COMMAND + "\n", PHYSICAL_COMMAND + "\r\nDo you want to continue? (y/n)");
		transport.On("\u0003", "\r\nFGT-01 (global) # ");
		transport.On("end\n", string.Empty);

		// Act
		Task<CommandResult> send = session.SendCommandAsync(PHYSICAL_COMMAND, cancellationToken: TestSessions.Token);

		// Assert
		DeviceReadException exception = await Assert.ThrowsAsync<DeviceReadException>(() => send);
		Assert.Contains("confirmation", exception.Message, StringComparison.Ordinal);
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a dry run of a port command writes nothing.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_OfAPortCommandAsADryRun_WritesNothing()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int writesBefore = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync(PHYSICAL_COMMAND, new CommandOptions { DryRun = true }, TestSessions.Token);

		// Assert
		Assert.True(result.IsDryRun);
		Assert.Equal(writesBefore, transport.Writes.Count);
	}

	#endregion
}
