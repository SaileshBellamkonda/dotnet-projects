// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Renci.SshNet;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The tunnel of a connection through a jump host: the bastion client and a forwarded port to the device on it, with the connection context (authentication material and host-key policy) of the
/// bastion.
/// </summary>
/// <remarks>
/// <para>
/// The tunnel does not dispose its resources: the connection passes them to its teardown sequence as separate entries (see <see cref="Resources"/> and <see cref="Context"/>), because closing a client can block and a
/// close that never returns must not keep the others from being closed. <see cref="Context"/> exists from construction and the bastion and the forwarded port from the moment
/// <see cref="OpenAsync"/> created them, so a caller that failed half way still releases exactly what exists (and still finds the reason a host key was rejected in <see cref="Context"/>).
/// </para>
/// <para>
/// The host key of the bastion is verified against the pin of the jump host; the device behind it is reached at <see cref="Host"/> and <see cref="Port"/>, the loopback end of the forwarded
/// port, but its own host key is verified against the pin of the device by the context the caller builds for it. The loopback listener accepts any local process while it is started; it is bound
/// to the loopback interface only.
/// </para>
/// </remarks>
internal sealed class SshTunnel
{
	private const string LOOPBACK = "127.0.0.1";

	private readonly string _targetHost;

	private readonly int _targetPort;

	private readonly TimeSpan _keepAlive;

	/// <summary>Initializes a new instance of the <see cref="SshTunnel"/> class and builds the connection context of the jump host.</summary>
	/// <param name="jump">The jump host.</param>
	/// <param name="targetHost">The device host the forwarded port leads to, as the jump host resolves it.</param>
	/// <param name="targetPort">The device port.</param>
	/// <param name="keepAlive">The keep-alive interval of the bastion client; <see cref="Timeout.InfiniteTimeSpan"/> for none.</param>
	/// <param name="settings">The settings of the connection.</param>
	/// <exception cref="DeviceAuthenticationException">The jump host has no usable credentials.</exception>
	internal SshTunnel(SshJumpHostOptions jump, string targetHost, int targetPort, TimeSpan keepAlive, SshConnectionSettings settings)
	{
		ArgumentNullException.ThrowIfNull(jump);
		ArgumentException.ThrowIfNullOrWhiteSpace(targetHost);
		ArgumentNullException.ThrowIfNull(settings);

		_targetHost = targetHost;
		_targetPort = targetPort;
		_keepAlive = keepAlive;

		string host = jump.Host!.Trim();
		Context = SshConnectionContextFactory.Create(
			host,
			jump.Port,
			host,
			jump.Port,
			new SshCredentials(jump.Username?.Trim(), jump.Password, jump.PrivateKey, jump.PrivateKeyPath, jump.PrivateKeyPassphrase),
			settings);
	}

	/// <summary>Gets the connection context of the jump host: its authentication material, and the reason its host key was rejected, if it was.</summary>
	/// <value>The context; the connection releases it (see <see cref="Resources"/> and <see cref="Context"/>).</value>
	internal SshConnectionContext Context { get; }

	/// <summary>Gets the bastion client.</summary>
	/// <value>The client, or <see langword="null"/> before <see cref="OpenAsync"/> created it. It exists from the moment it is created, connected or not.</value>
	internal SshClient? Bastion { get; private set; }

	/// <summary>Gets the forwarded port to the device on the bastion.</summary>
	/// <value>The port, or <see langword="null"/> before <see cref="OpenAsync"/> created it.</value>
	internal ForwardedPortLocal? Forward { get; private set; }

	/// <summary>Gets the address the device is reached at through the tunnel.</summary>
	/// <value>The loopback address of the local end of the forwarded port.</value>
	/// <exception cref="InvalidOperationException">The tunnel has not been opened.</exception>
	internal string Host => Forward is { } forward
		? forward.BoundHost
		: throw new InvalidOperationException("The tunnel has not been opened.");

	/// <summary>Gets the port the device is reached at through the tunnel.</summary>
	/// <value>The port the local end of the forwarded port is bound to.</value>
	/// <exception cref="InvalidOperationException">The tunnel has not been opened.</exception>
	internal int Port => Forward is { } forward
		? (int)forward.BoundPort
		: throw new InvalidOperationException("The tunnel has not been opened.");

	/// <summary>Lists the live resources of the tunnel in the order they are released: the forwarded port, then the bastion client.</summary>
	/// <returns>Two entries; <see langword="null"/> where a resource does not exist yet. The <see cref="Context"/> is released last, after the context of the device.</returns>
	internal IDisposable?[] Resources() => [Forward, Bastion];

	/// <summary>Connects the bastion and opens the forwarded port to the device on it.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the connection.</param>
	/// <returns>A <see cref="Task"/> that completes when the port accepts connections on <see cref="Host"/> and <see cref="Port"/>.</returns>
	/// <remarks>Whatever this method created before it failed is available through <see cref="Bastion"/> and <see cref="Forward"/>, and is the caller's to release.</remarks>
	internal async Task OpenAsync(CancellationToken cancellationToken)
	{
		// The client and the port are kept as soon as they exist, so a failure at any later line still leaves them to the caller's release.
		SshClient bastion = new(Context.ConnectionInfo) { KeepAliveInterval = _keepAlive };
		Bastion = bastion;
		bastion.HostKeyReceived += Context.OnHostKeyReceived;
		await SshConnection.ConnectClientAsync(bastion, cancellationToken).ConfigureAwait(false);

		// Bind to a free loopback port; the device is reached through it.
		ForwardedPortLocal forward = new(LOOPBACK, 0, _targetHost, (uint)_targetPort);
		Forward = forward;
		bastion.AddForwardedPort(forward);
		forward.Start();
	}
}
