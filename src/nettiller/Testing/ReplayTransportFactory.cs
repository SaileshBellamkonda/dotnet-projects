// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The transport factory of the replay protocol: it opens a connection that replays the recording of the host of the call, on the manual clock of the container.
/// </summary>
/// <remarks>
/// <para>
/// The recording is the one that the <see cref="ReplayRecordings"/> directory of the container holds for the host (a host without one is refused). Every connection replays it from the start, in the mode it was set with. The masker of the connection is built from the secrets of the request, of
/// the options of the credential domain and of the secrets contributors of the domain, as the recorder builds it, so a recording made with the secrets masked matches a session that writes them.
/// </para>
/// <para>
/// The connection runs on a <see cref="ManualTimeProvider"/>: the clock that the factory is given with the request (the <see cref="TimeProvider"/> of the container) must be one, because the replay advances it while the session waits. A connection without a shell (a file transfer) is refused:
/// the descriptor of the protocol says so and the client refuses before it asks the factory, so this is the answer to a caller that reaches the factory directly.
/// </para>
/// </remarks>
/// <param name="recordings">The directory that holds the recording of each host.</param>
/// <param name="services">The container, which holds the options and the secrets contributors of the credential domain.</param>
/// <param name="domain">The service key of the credential domain that the factory serves, or <see langword="null"/> for the default domain.</param>
internal sealed class ReplayTransportFactory(ReplayRecordings recordings, IServiceProvider services, string? domain) : IDeviceTransportFactory
{
	/// <summary>The message of the refusal of a connection that asks for no shell.</summary>
	internal const string NO_SHELL_MESSAGE = "The replay protocol serves no connection without a shell: file transfer is not available over the replay protocol.";

	/// <summary>The message of the refusal of a request whose clock is not a manual clock.</summary>
	internal const string NO_MANUAL_CLOCK_MESSAGE = "The replay protocol needs a ManualTimeProvider as the TimeProvider of the container.";

	/// <summary>The message of the refusal of a connection to a host that has no recording.</summary>
	internal const string NO_RECORDING_MESSAGE = "The replay protocol has no recording for this host.";

	/// <inheritdoc/>
	public string Name => ReplayProtocol.KEY;

	/// <inheritdoc/>
	/// <exception cref="DeviceUnsupportedException">The request asks for a connection without a shell, its clock is not a <see cref="ManualTimeProvider"/>, or its host has no recording; nothing was opened and the message is fixed.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session that receives the transport owns and disposes it.")]
	public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (cancellationToken.IsCancellationRequested)
		{
			return ValueTask.FromCanceled<IDeviceTransport>(cancellationToken);
		}

		if (!request.OpenShell)
		{
			return ValueTask.FromException<IDeviceTransport>(new DeviceUnsupportedException(NO_SHELL_MESSAGE));
		}

		if (request.TimeProvider is not ManualTimeProvider clock)
		{
			return ValueTask.FromException<IDeviceTransport>(new DeviceUnsupportedException(NO_MANUAL_CLOCK_MESSAGE));
		}

		if (!recordings.TryGet(request.Host, out SessionRecording? recording, out ReplayMode mode))
		{
			return ValueTask.FromException<IDeviceTransport>(new DeviceUnsupportedException(NO_RECORDING_MESSAGE));
		}

		NetTillerOptions options = domain is null
			? services.GetRequiredService<IOptions<NetTillerOptions>>().Value
			: services.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get(domain);
		return ValueTask.FromResult<IDeviceTransport>(new ReplayTransport(recording, mode, clock, new SecretMasker(ConnectionSecrets.Of(request, options, services, domain)), request.MaxBufferedOutputLength));
	}
}
