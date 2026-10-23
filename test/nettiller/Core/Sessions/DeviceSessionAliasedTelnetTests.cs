// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Tests that a session ends its lines with the Enter sequence of the platform, whatever session protocol it is reached over and however the device type was spelled: the core writes the same line feed over Telnet and over SSH,
/// for a key and for an alias of it, and it is the Telnet transport that turns it into CR LF on the wire.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionAliasedTelnetTests
{
	private static readonly DeviceDriverRegistry _registry = MultiProtocolLinux.Registry().ToBuilder()
		.AddAlias("legacy_linux", "linux")
		.Build();

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private ScriptedTransportFactory Factory(string name)
	{
		ScriptedTransportFactory factory = new(name, _time)
		{
			ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"],
		};
		return factory;
	}

	private DeviceConnectionOptions Options(string deviceType, bool telnet) => new()
	{
		Host = "device.example.com",
		Port = 22,
		DeviceType = deviceType,
		Username = "netops",
		Password = TestSessions.PASSWORD,
		TimeProvider = _time,
		DriverRegistry = _registry,
		Transport = telnet ? TransportDescriptor.ForTelnetLike() : TransportDescriptor.ForSshLike(),
	};

	/// <summary>
	/// Verifies that the line a command is written with ends in the Enter sequence of the platform over every session protocol, whether the device type is a key of the registry or an alias of one.
	/// </summary>
	/// <param name="deviceType">The device type, as the caller typed it.</param>
	/// <param name="telnet">Whether the session protocol is the Telnet-like one; otherwise the SSH-like one.</param>
	/// <param name="expectedWrite">The text the transport must have received for the command.</param>
	[Theory]
	[InlineData("linux", true, "uname -r\n")]
	[InlineData("legacy_linux", true, "uname -r\n")]
	[InlineData("linux", false, "uname -r\n")]
	[InlineData("legacy_linux", false, "uname -r\n")]
	public async Task SendCommandAsync_EndsTheLineWithTheEnterOfThePlatform_WhateverTheSessionProtocol(string deviceType, bool telnet, string expectedWrite)
	{
		// Arrange
		ScriptedTransportFactory ssh = Factory(TestProtocols.SSH);
		ScriptedTransportFactory telnetFactory = Factory(TestProtocols.TELNET);
		DeviceSessionFactory factory = new([ssh, telnetFactory]);
		await using DeviceSession session = await factory.ConnectAsync(Options(deviceType, telnet), Ct);

		// Act
		CommandResult result = await session.SendCommandAsync("uname -r", null, Ct);

		// Assert
		ScriptedTransportFactory used = telnet ? telnetFactory : ssh;
		ScriptedDeviceTransport transport = Assert.Single(used.Transports);
		Assert.Contains(expectedWrite, transport.Writes);
		Assert.Equal("6.8.0-generic", result.Output);
	}
}
