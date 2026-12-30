// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// A deployed router of the Core-only live tier: the node as the public API sees it, and the few things only the node itself can tell (its own view of the configuration and of its SSH connections),
/// read through <c>containerlab exec</c>, which does not go through the engine under test.
/// </summary>
/// <param name="Lab">The deployed lab.</param>
/// <param name="Node">The node as a consumer of the public API connects to it.</param>
/// <param name="Image">The image that ran, for the test output.</param>
/// <param name="ConnectionTableCommand">The command that prints the TCP connection table of the network namespace the node's SSH server listens in, in the format of <c>/proc/net/tcp</c>.</param>
/// <param name="RetriesRefusedLogins">
/// Whether the node refuses logins for a while when it gets many of them, so that the clients of the rows retry a refused login (<see cref="RouterClient.Create(RouterNode, bool)"/>). RouterOS accepts a burst of about
/// 20 logins and then about one every ten seconds, and answers the others as it answers a wrong password.
/// </param>
internal sealed record RouterNode(DeployedContainerLab Lab, LiveNode Node, string Image, string ConnectionTableCommand, bool RetriesRefusedLogins = false)
{
	/// <summary>Gets the target of the node for the one-shot calls of <see cref="INetTillerClient"/>.</summary>
	public DeviceTarget Target => new(Node.Connection.Host, Node.Connection.Port, Node.DeviceType, RouterLab.NODE);

	/// <summary>Gets the target of the node without a device type, for detection.</summary>
	public DeviceTarget UntypedTarget => new(Node.Connection.Host, Node.Connection.Port, DeviceType: null, RouterLab.NODE);

	/// <summary>Runs a command inside the node as root and fails the test when it exits with a non-zero code.</summary>
	/// <param name="command">The command; containerlab splits it into words itself, so a shell script goes in <c>sh -c "..."</c> without a double quote inside.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The standard output.</returns>
	public async Task<string> ExecAsync(string command, CancellationToken cancellationToken)
	{
		ContainerLabExecResult result = await Lab.ExecAsync(RouterLab.NODE, command, cancellationToken).ConfigureAwait(false);
		Assert.True(result.ExitCode == 0, $"`{command}` inside the {Node.Name} node exited with {result.ExitCode}: {result.Stdout}{result.Stderr}");
		return result.Stdout;
	}

	/// <summary>Counts the established TCP connections to the node's SSH server, as the node itself sees them.</summary>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The number of established connections whose local port is the SSH port.</returns>
	public async Task<int> CountSshConnectionsAsync(CancellationToken cancellationToken) =>
		TcpConnectionTable.CountEstablished(await ExecAsync(ConnectionTableCommand, cancellationToken).ConfigureAwait(false), RouterLab.SSH_PORT);
}

/// <summary>Reads the TCP connection table of a Linux network namespace (<c>/proc/net/tcp</c> and <c>/proc/net/tcp6</c>).</summary>
internal static class TcpConnectionTable
{
	/// <summary>The state column value of an established connection.</summary>
	private const string ESTABLISHED = "01";

	/// <summary>Counts the established connections whose local port is a given port.</summary>
	/// <param name="table">The text of one or more connection tables, header lines included.</param>
	/// <param name="localPort">The local port.</param>
	/// <returns>The number of rows in state <c>01</c> whose local address ends in the port, in hexadecimal.</returns>
	public static int CountEstablished(string table, int localPort)
	{
		ArgumentNullException.ThrowIfNull(table);

		string port = localPort.ToString("X4", CultureInfo.InvariantCulture);
		return table
			.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			.Select(static line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
			.Count(columns => columns.Length > 3 && columns[1].EndsWith(":" + port, StringComparison.OrdinalIgnoreCase) && columns[3] == ESTABLISHED);
	}
}

/// <summary>
/// A NetTiller client of the live tier pointed at a router, built the way a consumer builds one (<c>AddNetTiller</c> and <c>UseSshProtocol</c>), with every log line of the engine captured so that a test can
/// prove the device's own text did not reach the log.
/// </summary>
internal sealed class RouterClient : IDisposable
{
	private readonly ServiceProvider _provider;

	private RouterClient(ServiceProvider provider, CapturingLoggerProvider logs)
	{
		_provider = provider;
		Logs = logs;
		Client = provider.GetRequiredService<INetTillerClient>();
		Factory = provider.GetRequiredService<IDeviceSessionFactory>();
	}

	/// <summary>Gets the client.</summary>
	public INetTillerClient Client { get; }

	/// <summary>Gets the session factory (the one the client itself uses).</summary>
	public IDeviceSessionFactory Factory { get; }

	/// <summary>Gets the log lines the engine wrote, at every level.</summary>
	public CapturingLoggerProvider Logs { get; }

	/// <summary>Creates a client for a router; the lab generates the host key per deployment, so any key is accepted.</summary>
	/// <param name="node">The router.</param>
	/// <param name="withDeviceType">Whether the client's options name the device type of the node; <see langword="false"/> leaves it unset, as a caller that wants it detected does.</param>
	/// <returns>The client; dispose it when the test ends.</returns>
	public static RouterClient Create(LiveNode node, bool withDeviceType = true) => Create(node, withDeviceType, retryRefusedLogins: false);

	/// <summary>
	/// Creates a client for a deployed router. A router that refuses logins when it gets many of them (<see cref="RouterNode.RetriesRefusedLogins"/>) gets a client whose session factory retries a refused login for a
	/// while: the preparation of the lab has proved the password, so a login that is refused afterwards is the throttle of the router, and a wrong password still fails once the time is up.
	/// </summary>
	/// <param name="router">The router.</param>
	/// <param name="withDeviceType">Whether the client's options name the device type of the node; <see langword="false"/> leaves it unset, as a caller that wants it detected does.</param>
	/// <returns>The client; dispose it when the test ends.</returns>
	public static RouterClient Create(RouterNode router, bool withDeviceType = true)
	{
		ArgumentNullException.ThrowIfNull(router);

		return Create(router.Node, withDeviceType, router.RetriesRefusedLogins);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The logger provider is owned and disposed by the service provider.")]
	private static RouterClient Create(LiveNode node, bool withDeviceType, bool retryRefusedLogins)
	{
		ArgumentNullException.ThrowIfNull(node);

		CapturingLoggerProvider logs = new();
		ServiceCollection services = new();
		_ = services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
		_ = services.AddNetTillerWithDefaultDrivers(options =>
		{
			options.Username = node.Connection.Username;
			options.Password = node.Connection.Password;
			options.DeviceType = withDeviceType ? node.DeviceType : null;
			options.ConnectionTimeout = node.Connection.ConnectionTimeout;
			options.ReadTimeout = node.Connection.ReadTimeout;
			options.SessionCloseTimeout = node.Connection.SessionCloseTimeout;
		}).UseSshProtocol(static ssh => ssh.HostKeyVerification = SshHostKeyVerificationMode.AcceptAny).AddRouterOsAlgorithms(node.DeviceType);

		if (retryRefusedLogins)
		{
			_ = services.AddRefusedLoginRetry();
		}

		return new RouterClient(services.BuildServiceProvider(), logs);
	}

	/// <inheritdoc/>
	public void Dispose() => _provider.Dispose();
}
