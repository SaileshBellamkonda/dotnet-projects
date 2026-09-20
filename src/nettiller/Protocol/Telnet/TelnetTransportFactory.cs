// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// Opens Telnet connections for the client: the factory registered under <see cref="TelnetOptions.PROTOCOL_KEY"/>.
/// </summary>
/// <remarks>
/// <para>
/// Telnet is refused before anything is opened unless <see cref="TelnetOptions.Allow"/> is set, with a fixed <see cref="DeviceUnsupportedException"/>. The options are read at every connect, so
/// switching the opt-in on or off applies to the next connection. There is no authentication at this layer: the login of a Telnet device is a dialog the session runs after the connection is open,
/// so the user name and password of the request are not used here.
/// </para>
/// </remarks>
internal sealed class TelnetTransportFactory : IDeviceTransportFactory
{
	/// <summary>The message of the refusal while Telnet is not allowed.</summary>
	internal const string DISABLED_MESSAGE = "Telnet is disabled. It sends the login and every command in clear text and cannot verify the device. Set TelnetOptions.Allow to true (UseTelnetProtocol(options => options.Allow = true)) to use it.";

	/// <summary>The message of the refusal of a connection without an interactive channel.</summary>
	internal const string NO_SHELLLESS_CONNECTION_MESSAGE = "A Telnet connection always carries the interactive channel, so a connection without one is not available. Select a protocol that offers one with the matching Use...Protocol verb.";

	private readonly Func<TelnetOptions> _options;

	/// <summary>Initializes a new instance of the <see cref="TelnetTransportFactory"/> class.</summary>
	/// <param name="options">Returns the current options of the credential domain.</param>
	internal TelnetTransportFactory(Func<TelnetOptions> options)
	{
		ArgumentNullException.ThrowIfNull(options);

		_options = options;
	}

	/// <summary>Gets the description of the Telnet protocol that <c>UseTelnetProtocol</c> registers with the factory.</summary>
	/// <value>
	/// A descriptor whose key is <see cref="TelnetOptions.PROTOCOL_KEY"/>, whose default port is the Telnet port (<see cref="TelnetOptions.DEFAULT_PORT"/>), needs a password and takes no user name requirement and no private key, logs in with a dialog in the session, carries neither a file
	/// channel nor a connection without a shell, goes straight to the transport when a configuration is read, and is reported to the telemetry as <c>telnet</c>.
	/// </value>
	/// <remarks>The verb registers this descriptor with <see cref="TelnetOptions.DefaultPort"/> of the credential domain as the port that replaces the constant, so the descriptor the container serves carries the configured port.</remarks>
	internal static TransportDescriptor Descriptor { get; } = new()
	{
		Key = TelnetOptions.PROTOCOL_KEY,
		DefaultPort = TelnetOptions.DEFAULT_PORT,
		RequiresUsername = false,
		AcceptedSecrets = TransportSecretKinds.Password,
		Login = TransportLoginStyle.InBandDialog,
		SupportsFileChannel = false,
		SupportsShelllessConnection = false,
		TelemetryName = TelnetOptions.PROTOCOL_KEY,
		SkipsConfigPreflight = true,
	};

	/// <inheritdoc/>
	public string Name => TelnetOptions.PROTOCOL_KEY;

	/// <inheritdoc/>
	/// <exception cref="DeviceUnsupportedException">Telnet is not allowed by <see cref="TelnetOptions.Allow"/>, or the request asks for a connection without a shell (<see cref="DeviceTransportRequest.OpenShell"/> is <see langword="false"/>), which Telnet cannot serve; nothing was opened.</exception>
	/// <exception cref="ArgumentException">The request is not valid.</exception>
	/// <exception cref="DeviceConnectTimeoutException">The connection was not made within <see cref="DeviceTransportRequest.ConnectionTimeout"/>.</exception>
	/// <exception cref="DeviceConnectionException">The connection could not be made: the socket failed, or anything else went wrong while connecting; the exception that caused it is the inner exception.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership of the client moves to the returned transport; every failure path disposes it.")]
	public async ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (!_options().Allow)
		{
			throw new DeviceUnsupportedException(DISABLED_MESSAGE);
		}

		if (!request.OpenShell)
		{
			throw new DeviceUnsupportedException(NO_SHELLLESS_CONNECTION_MESSAGE);
		}

		IReadOnlyList<string> problems = request.Validate();
		if (problems.Count > 0)
		{
			throw new ArgumentException(string.Join(' ', problems), nameof(request));
		}

		cancellationToken.ThrowIfCancellationRequested();
		Microsoft.Extensions.Logging.ILogger logger = request.Logger ?? NullLogger.Instance;
		TelnetLog.ConnectionUsed(logger, request.Host, request.Port);

		TcpClient client = new() { NoDelay = true };
		try
		{
			using CancellationTokenSource timeout = new(request.ConnectionTimeout, request.TimeProvider);
			using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
			await client.ConnectAsync(request.Host, request.Port, linked.Token).ConfigureAwait(false);
			return TelnetTransport.Start(client, request);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			client.Dispose();
			throw;
		}
		catch (OperationCanceledException)
		{
			client.Dispose();
			TelnetLog.ConnectFailed(logger, request.Host, request.Port, nameof(DeviceConnectTimeoutException));
			throw new DeviceConnectTimeoutException($"Timed out connecting to '{request.Host}:{request.Port}'.");
		}
		catch (SocketException ex)
		{
			client.Dispose();
			string cause = ex.SocketErrorCode.ToString();
			TelnetLog.ConnectFailed(logger, request.Host, request.Port, cause);
			throw new DeviceConnectionException($"Failed to connect to '{request.Host}:{request.Port}' ({cause}).", ex);
		}
		catch (NetTillerException ex)
		{
			client.Dispose();
			string outcome = ex.GetType().Name;
			TelnetLog.ConnectFailed(logger, request.Host, request.Port, outcome);
			throw;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			// Anything else the platform throws while connecting (here, a clock that cannot create the timer of the connection timeout) is still a failed connection: its text is not repeated, only its type is named.
			client.Dispose();
			string outcome = ex.GetType().Name;
			TelnetLog.ConnectFailed(logger, request.Host, request.Port, outcome);
			throw new DeviceConnectionException($"Failed to connect to '{request.Host}:{request.Port}' ({outcome}).", ex);
		}
	}
}
