// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Tests that <see cref="DeviceSessionFactory"/> hands the terminal type and size of the platform to the transport: the transport receives what the descriptor says, whatever it is.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionFactoryTerminalTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private readonly ManualTimeProvider _time = new();

	private DeviceConnectionOptions Options(DeviceDriverRegistry? registry = null, string deviceType = "linux") =>
		new()
		{
			Host = "device.example.com",
			Port = 2222,
			DeviceType = deviceType,
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			TimeProvider = _time,
			DriverRegistry = registry,
		};

	/// <summary>
	/// Verifies that the request the transport receives carries the terminal type and size of the descriptor the session was opened with, for the defaults and for settings of the platform's own.
	/// </summary>
	/// <param name="termType">The terminal type of the descriptor.</param>
	/// <param name="columns">The column count of the descriptor.</param>
	/// <param name="rows">The row count of the descriptor.</param>
	[Theory]
	[InlineData("vt100", 511, 1000)]
	[InlineData("xterm", 200, 50)]
	[InlineData("ansi", 80, 24)]
	[InlineData("vt100", 132, 1000)]
	public async Task ConnectAsync_WithATerminalOnTheDescriptor_CarriesItInTheRequest(string termType, int columns, int rows)
	{
		// Arrange
		PlatformDescriptor linux = Contracts.VendorDescriptors.Linux();
		PlatformDescriptor descriptor = linux with
		{
			Name = "terminal_probe",
			Aliases = [],
			Terminal = linux.Terminal with { TermType = termType, PtyColumns = columns, PtyRows = rows },
		};
		ScriptedTransportFactory ssh = new(TestProtocols.SSH, _time);
		DeviceSessionFactory factory = new([ssh]);

		// Act
		await using DeviceSession session = await factory.ConnectAsync(Options(DescriptorDriver.RegistryOf(descriptor), "terminal_probe"), Ct);

		// Assert
		DeviceTransportRequest request = Assert.Single(ssh.Requests);
		Assert.Equal(termType, request.TerminalType);
		Assert.Equal(columns, request.TerminalColumns);
		Assert.Equal(rows, request.TerminalRows);
	}

	/// <summary>
	/// Verifies that opening a transport directly for a terminal specification hands the three values on as they are.
	/// </summary>
	[Fact]
	public async Task OpenTransportAsync_WithATerminalSpecification_CarriesItsThreeValues()
	{
		// Arrange
		ScriptedTransportFactory ssh = new(TestProtocols.SSH, _time);
		DeviceSessionFactory factory = new([ssh]);
		TerminalSpec terminal = new() { TermType = "xterm", PtyColumns = 200, PtyRows = 50 };

		// Act
		await using IDeviceTransport transport = await factory.OpenTransportAsync(TestProtocols.SSH, terminal, Options(), Ct);

		// Assert
		DeviceTransportRequest request = Assert.Single(ssh.Requests);
		Assert.Equal("xterm", request.TerminalType);
		Assert.Equal(200, request.TerminalColumns);
		Assert.Equal(50, request.TerminalRows);
		Assert.True(transport.IsAlive);
	}
}
