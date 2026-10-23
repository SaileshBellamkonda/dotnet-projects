// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;
using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Tests that <see cref="DeviceConnectionOptions"/> holds no port of its own: the port of a connection is decided by the resolution of the call (the target, the options of the credential domain, the default port of the
/// session protocol), so code that opens a session directly states the port it wants.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceConnectionOptionsPortTests
{
	/// <summary>
	/// Verifies that the port is a required member, so that no port number is assumed when a caller builds the options itself.
	/// </summary>
	[Fact]
	public void Port_IsARequiredMember()
	{
		// Arrange
		PropertyInfo port = typeof(DeviceConnectionOptions).GetProperty(nameof(DeviceConnectionOptions.Port))!;

		// Act
		bool required = port.GetCustomAttribute<RequiredMemberAttribute>() is not null;

		// Assert
		Assert.Equal(typeof(int), port.PropertyType);
		Assert.True(required);
	}

	/// <summary>
	/// Verifies that the port a caller states reaches the connection request of the transport unchanged.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ConnectAsync_PassesTheStatedPortToTheTransportFactory()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedTransportFactory factory = new(TestProtocols.SSH, time, new EventLog());
		DeviceSessionFactory sessions = new([factory]);
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 2200,
			DeviceType = "linux",
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			TimeProvider = time,
		};

		// Act
		await using DeviceSession session = await sessions.ConnectAsync(options, TestSessions.Token);

		// Assert
		Assert.Equal(2200, Assert.Single(factory.Requests).Port);
	}
}
