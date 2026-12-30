// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Opens SSH connections for the client: the factory registered under <see cref="SshOptions.PROTOCOL_KEY"/>.
/// </summary>
/// <remarks>
/// <para>
/// The factory reads the <see cref="SshOptions"/> of its credential domain each time it connects, so a change of the options (a rotated host key, a new jump host) applies to the next
/// connection without restarting the application. A connection that is already open is not affected. Invalid options fail the connect with an
/// <see cref="OptionsValidationException"/> that lists every problem. The exception is the one place where a change is not followed: <see cref="SshOptions.DefaultPort"/> is read once, when the descriptor
/// of the protocol is first resolved (see <see cref="Descriptor"/>), because the core resolves the port of a call from the descriptor.
/// </para>
/// <para>
/// A request that does not open a shell (<see cref="DeviceTransportRequest.OpenShell"/> is <see langword="false"/>) gets a connection that is established and authenticated like any other and carries no
/// channel; it is served by <see cref="SshChannelOnlyTransport"/>.
/// </para>
/// </remarks>
internal sealed class SshTransportFactory : IDeviceTransportFactory
{
	private readonly Func<SshOptions> _options;

	private readonly SshClientStack _stack;

	/// <summary>Initializes a new instance of the <see cref="SshTransportFactory"/> class.</summary>
	/// <param name="options">Returns the current options of the credential domain.</param>
	/// <param name="stack">The SSH client of the credential domain.</param>
	internal SshTransportFactory(Func<SshOptions> options, SshClientStack stack)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(stack);

		_options = options;
		_stack = stack;
	}

	/// <summary>Gets the description of the SSH protocol that <c>UseSshProtocol</c> registers with the factory.</summary>
	/// <value>
	/// A descriptor whose key is <see cref="SshOptions.PROTOCOL_KEY"/>, whose default port is the SSH port (<see cref="SshOptions.DEFAULT_PORT"/>), needs a user name and a password or a private key, authenticates in the transport, carries a file channel and a connection without a shell, and is
	/// reported to the telemetry as <c>ssh</c>.
	/// </value>
	/// <remarks>The verb registers this descriptor with <see cref="SshOptions.DefaultPort"/> of the credential domain as the port that replaces the constant, so the descriptor the container serves carries the configured port.</remarks>
	internal static TransportDescriptor Descriptor { get; } = new()
	{
		Key = SshOptions.PROTOCOL_KEY,
		DefaultPort = SshOptions.DEFAULT_PORT,
		RequiresUsername = true,
		AcceptedSecrets = TransportSecretKinds.Password | TransportSecretKinds.PrivateKey,
		Login = TransportLoginStyle.TransportAuthenticated,
		TelemetryName = SshOptions.PROTOCOL_KEY,
	};

	/// <inheritdoc/>
	public string Name => SshOptions.PROTOCOL_KEY;

	/// <inheritdoc/>
	/// <exception cref="ArgumentException">The request is not valid.</exception>
	/// <exception cref="OptionsValidationException">The SSH options are not valid.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership of the connection moves to the returned transport; when starting the transport fails, the catch block disposes the connection.")]
	public async ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		SshOptions options = _options();
		ValidateOptionsResult validation = new SshOptionsValidator().Validate(null, options);
		if (validation.Failed)
		{
			throw new OptionsValidationException(Options.DefaultName, typeof(SshOptions), validation.Failures ?? []);
		}

		SshConnection connection = await SshConnection.OpenAsync(request, options, _stack, cancellationToken).ConfigureAwait(false);
		try
		{
			return request.OpenShell ? SshShellTransport.Start(connection, request) : SshChannelOnlyTransport.Start(connection);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			await connection.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}
}
