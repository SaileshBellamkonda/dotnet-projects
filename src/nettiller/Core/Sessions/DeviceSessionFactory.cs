// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// The default <see cref="IDeviceSessionFactory"/>: opens the transport of the session protocol of the credential domain through the registered transport factories, and prepares the session on it.
/// </summary>
/// <remarks>
/// <para>
/// The session protocol of the credential domain decides the transport (the descriptor of the protocol, which a package of the protocol supplies; the device type names a platform only, and its platform must accept the login style of the protocol), the
/// key of the descriptor is the name of the transport factory, and the factory is found among the ones registered for
/// the credential domain: the last registered factory of a name wins, so a host can replace a transport. A transport
/// that is not registered is reported with a fixed message that points at the <c>Use...Protocol</c> verbs of the
/// NetTiller builder. The connection request
/// carries the resolved endpoint, credentials, timeouts and limits and the terminal size of the platform; what only one protocol needs is an option of its package. A platform that asks for terminal options in the login
/// name (<see cref="TerminalSpec.LoginNameSuffix"/>) gets them appended to the account name of a connection that opens a shell, unless the name holds a plus sign already.
/// </para>
/// <para>
/// The host selects a protocol with its <c>Use...Protocol</c> verb, and that selection is the consent to use the transport: no factory is filtered out by its name. A failure to open the transport leaves
/// nothing behind (the factory releases what it created); a failure to prepare the session closes the transport.
/// </para>
/// <para>
/// The device type is resolved with the driver registry of the connection options, and the registry is required: the factory has no registry of its own to fall back to, so options without one are refused with a fixed message
/// (<see cref="DeviceUnsupportedException"/>), before the transport layer is asked for anything.
/// </para>
/// </remarks>
internal sealed class DeviceSessionFactory : IDeviceSessionFactory, IDeviceFileConnectionFactory
{
	private const string NO_SHELLLESS_CONNECTION_MESSAGE = "A connection without a shell is not available over the session protocol of this credential domain. Select a protocol that offers one with the matching Use...Protocol verb.";

	private readonly IDeviceTransportFactory[] _factories;

	/// <summary>Initializes a new instance of the <see cref="DeviceSessionFactory"/> class.</summary>
	/// <param name="factories">The transport factories registered for the credential domain, in registration order.</param>
	/// <exception cref="ArgumentNullException"><paramref name="factories"/> is <see langword="null"/>.</exception>
	internal DeviceSessionFactory(IEnumerable<IDeviceTransportFactory> factories)
	{
		ArgumentNullException.ThrowIfNull(factories);

		_factories = [.. factories];
	}

	/// <inheritdoc/>
	public async Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(options);

		DeviceDriverRegistry registry = DeviceSession.RequireRegistry(options);
		TransportDescriptor protocol = registry.RequireProtocol(options.DeviceType, options.Transport);
		DeviceDriver driver = registry.Resolve(options.DeviceType);
		IDeviceTransport transport = await OpenTransportAsync(protocol.Key, driver.Platform.Terminal, options, cancellationToken).ConfigureAwait(false);
		return await DeviceSession.CreateAsync(transport, options, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <remarks>The transport is opened with <see cref="DeviceTransportRequest.OpenShell"/> set to <see langword="false"/>;
	/// a protocol whose descriptor does not support a connection without a shell
	/// (<see cref="TransportDescriptor.SupportsShelllessConnection"/>) is refused with a fixed message, before anything is
	/// opened.</remarks>
	public async Task<DeviceFileConnection> ConnectFileChannelAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(options);

		DeviceDriverRegistry registry = DeviceSession.RequireRegistry(options);
		TransportDescriptor protocol = registry.RequireProtocol(options.DeviceType, options.Transport);
		DeviceDriver driver = registry.Resolve(options.DeviceType);
		if (!protocol.SupportsShelllessConnection)
		{
			throw new DeviceUnsupportedException(NO_SHELLLESS_CONNECTION_MESSAGE);
		}

		IDeviceTransport transport = await OpenTransportCoreAsync(protocol.Key, driver.Platform.Terminal, options, openShell: false, cancellationToken).ConfigureAwait(false);
		return DeviceFileConnection.ForTransport(transport, options, protocol);
	}

	/// <summary>Opens the transport of a name.</summary>
	/// <param name="transportName">The name of the transport.</param>
	/// <param name="terminal">The terminal of the platform.</param>
	/// <param name="options">The resolved connection options.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>The open transport, ready for the first read.</returns>
	/// <exception cref="DeviceUnsupportedException">No factory is registered for <paramref name="transportName"/>; the message is fixed.</exception>
	/// <exception cref="DeviceConnectionException">The connection request is not valid; the message names the members and never their values.</exception>
	internal ValueTask<IDeviceTransport> OpenTransportAsync(string transportName, TerminalSpec terminal, DeviceConnectionOptions options, CancellationToken cancellationToken) =>
		OpenTransportCoreAsync(transportName, terminal, options, openShell: true, cancellationToken);

	private async ValueTask<IDeviceTransport> OpenTransportCoreAsync(string transportName, TerminalSpec terminal, DeviceConnectionOptions options, bool openShell, CancellationToken cancellationToken)
	{
		IDeviceTransportFactory factory = DeviceTransportFactoryResolver.Resolve(_factories, transportName);
		DeviceTransportRequest request = new()
		{
			Host = options.Host,
			Port = options.Port,
			DeviceType = options.DeviceType,
			Username = openShell ? WithLoginOptions(options.Username, terminal) : options.Username,
			Password = options.Password,
			PrivateKey = options.PrivateKey,
			PrivateKeyPath = options.PrivateKeyPath,
			PrivateKeyPassphrase = options.PrivateKeyPassphrase,
			ConnectionTimeout = options.ConnectionTimeout,
			SessionCloseTimeout = options.SessionCloseTimeout,
			MaxBufferedOutputLength = options.MaxBufferedOutputLength,
			Encoding = options.Encoding,
			TerminalType = terminal.TermType,
			TerminalColumns = terminal.PtyColumns,
			TerminalRows = terminal.PtyRows,
			TimeProvider = options.TimeProvider,
			Logger = options.Logger,
			OnSessionCloseAbandoned = options.OnSessionCloseAbandoned,
			OpenShell = openShell,
		};

		IReadOnlyList<string> problems = request.Validate();
		if (problems.Count > 0)
		{
			throw new DeviceConnectionException("The connection request is not valid: " + string.Join(" ", problems));
		}

		return await factory.CreateAsync(request, cancellationToken).ConfigureAwait(false);
	}

	// The options of the platform are appended to the name of the account for a connection that opens a shell, unless the caller put options in the name already (a plus sign is where RouterOS starts them).
	private static string? WithLoginOptions(string? userName, TerminalSpec terminal) =>
		terminal.LoginNameSuffix is { } suffix && !string.IsNullOrEmpty(userName) && !userName.Contains('+', StringComparison.Ordinal)
			? userName + suffix
			: userName;
}
