// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Live;

/// <summary>
/// A real device or server of the Core-only live tier, described the way a consumer of the public API sees it: the connection options of
/// <see cref="IDeviceSessionFactory.ConnectAsync"/> plus what a measurement or a probe may do with it.
/// </summary>
/// <remarks>
/// The live tier uses nothing but the public API of <c>NetTiller.Core</c> (<see cref="IDeviceSessionFactory"/>, <see cref="DeviceSession"/>, <see cref="INetTillerClient"/>), so the same
/// classes keep working when the engine behind it is replaced.
/// </remarks>
/// <param name="Name">The platform name used in reports, for example <c>linux</c>, <c>frr</c>, <c>nokia_srl</c> or <c>vyos</c>.</param>
/// <param name="Connection">The options a session is opened with. The host-key policy is not among them: it is an option of the SSH transport of the client that opens the session (see <see cref="LiveClient"/>).</param>
/// <param name="ShowCommand">A harmless read-only command whose output is the measured "one show command".</param>
/// <param name="HasConfigMode">Whether the driver of the platform has a configuration mode to enter and leave.</param>
internal sealed record LiveNode(string Name, DeviceConnectionOptions Connection, string ShowCommand, bool HasConfigMode)
{
	/// <summary>Gets the device type of the node, as the driver registry knows it.</summary>
	public string DeviceType => Connection.DeviceType;

	/// <summary>Gets the <c>host:port</c> of the node.</summary>
	public string Address => string.Create(CultureInfo.InvariantCulture, $"{Connection.Host}:{Connection.Port}");

	/// <summary>Creates the live node of a real SSH server: its login and, when the target has one, its sudo secret.</summary>
	/// <param name="target">The SSH server.</param>
	/// <param name="withSecret">Whether the node carries the sudo secret of the target (a Linux session then elevates, and has a configuration mode).</param>
	/// <returns>The node.</returns>
	public static LiveNode FromTarget(SshTarget target, bool withSecret = false)
	{
		ArgumentNullException.ThrowIfNull(target);

		DeviceConnectionOptions connection = new()
		{
			Host = target.Host,
			Port = target.Port,
			DeviceType = target.DeviceType,
			Username = target.User,
			Password = target.Password,
			PrivilegedModeSecret = withSecret ? target.Secret : null,
			DriverRegistry = AllDrivers.Registry,
			Transport = TransportDescriptor.ForSshLike(),
			ConnectionTimeout = TimeSpan.FromSeconds(20),
			ReadTimeout = TimeSpan.FromSeconds(20),
			SessionCloseTimeout = TimeSpan.FromSeconds(5),
		};

		return new LiveNode(target.DeviceType, connection, "uname -a", HasConfigMode: withSecret && target.Secret is not null);
	}

	/// <summary>Creates the live node of a lab router (the client accepts any host key, as the lab generates one per deployment).</summary>
	/// <param name="name">The platform name.</param>
	/// <param name="host">The host to connect to (the published port of the node).</param>
	/// <param name="port">The SSH port.</param>
	/// <param name="deviceType">The NetTiller device type.</param>
	/// <param name="user">The login user.</param>
	/// <param name="password">The login password.</param>
	/// <param name="showCommand">The read-only command to time.</param>
	/// <returns>The node.</returns>
	public static LiveNode ForLabRouter(string name, string host, int port, string deviceType, string user, string password, string showCommand)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentException.ThrowIfNullOrWhiteSpace(host);
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceType);
		ArgumentException.ThrowIfNullOrWhiteSpace(showCommand);

		DeviceConnectionOptions connection = new()
		{
			Host = host,
			Port = port,
			DeviceType = deviceType,
			Username = user,
			Password = password,
			DriverRegistry = AllDrivers.Registry,
			Transport = TransportDescriptor.ForSshLike(),
			ConnectionTimeout = TimeSpan.FromSeconds(60),
			ReadTimeout = TimeSpan.FromSeconds(60),
			SessionCloseTimeout = TimeSpan.FromSeconds(20),
		};

		return new LiveNode(name, connection, showCommand, HasConfigMode: true);
	}
}
