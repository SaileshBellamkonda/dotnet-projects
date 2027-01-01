// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the resolved endpoint is experimental; the lease carries it

using GoldBull.NetTiller.Core.Capabilities;
using GoldBull.NetTiller.Core.Sessions;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// A lease of a device for a protocol other than the command line: the connection of the package of the protocol, and the slot it counts in. Disposing it closes the facilities and the connection and gives the slot back, unless the request asked for reuse (see <see cref="DisposeAsync"/>).
/// </summary>
/// <remarks>
/// Governance differs from <see cref="DeviceSessionLease"/>. What a caller does with the session of a command-line lease is not filtered again after the lease was opened, while each operation that
/// <see cref="Operations.IDeviceOperationRunner"/> runs on an endpoint lease is checked and passes the whole pipeline. What a caller does with <see cref="Connection{T}"/> outside the runner is not governed.
/// </remarks>
public sealed class DeviceEndpointLease : IDeviceLeaseHandle
{
	internal const string WRONG_CONNECTION_MESSAGE = "The connection of this endpoint lease is not of the requested type.";

	internal const string CAPABILITIES_REFUSED_MESSAGE =
		"The facilities of an endpoint lease are not available while the output is redacted (NetTillerOptions.RedactCommandOutput): a facility can hand out device text as the device printed it.";

	private readonly EndpointSession _session;

	private readonly Func<EndpointSession, bool, ValueTask>? _giveBack;

	private readonly Action? _onLost;

	private readonly bool _redactsOutput;

	private CancellationTokenRegistration _lostRegistration;

	private readonly Lock _streamGate = new();

	// The streams of the lease that have not ended; its disposal ends them.
	private List<IAsyncDisposable>? _streams;

	private int _lost;

	private int _failed;

	private int _disposed;

	internal DeviceEndpointLease(
		ResolvedEndpoint endpoint,
		DeviceEndpointInfo info,
		IAsyncDisposable connection,
		long fenceToken,
		LeaseCapabilities capabilities,
		BoundedCloser closer,
		Func<ValueTask> releaseSlot,
		Action? onLost = null,
		CancellationToken lostToken = default)
		: this(endpoint, new EndpointSession(connection, info, capabilities, closer, releaseSlot), fenceToken, giveBack: null, onLost, redactsOutput: false, lostToken)
	{
	}

	// The lease of an open connection. Without a way to give the connection back, the disposal of the lease closes it.
	internal DeviceEndpointLease(
		ResolvedEndpoint endpoint,
		EndpointSession session,
		long fenceToken,
		Func<EndpointSession, bool, ValueTask>? giveBack,
		Action? onLost,
		bool redactsOutput,
		CancellationToken lostToken)
	{
		ArgumentNullException.ThrowIfNull(endpoint);
		ArgumentNullException.ThrowIfNull(session);

		Endpoint = endpoint;
		Info = session.Info;
		_session = session;
		FenceToken = fenceToken;
		LostToken = lostToken;
		_giveBack = giveBack;
		_onLost = onLost;
		_redactsOutput = redactsOutput;

		// Registering last: a token that is already cancelled runs the callback at once, and it needs every field above.
		_lostRegistration = lostToken.CanBeCanceled ? lostToken.Register(OnLost) : default;
	}

	/// <summary>Gets the endpoint that is leased.</summary>
	[Experimental("GBNP0003", Message = "The resolved endpoint is experimental and may change in a minor release.")]
	public ResolvedEndpoint Endpoint { get; }

	/// <summary>Gets what the connect step learned about the server.</summary>
	public DeviceEndpointInfo Info { get; }

	/// <inheritdoc/>
	public string Identity => Endpoint.Identity;

	/// <inheritdoc/>
	public long FenceToken { get; }

	/// <inheritdoc/>
	public CancellationToken LostToken { get; }

	// The actor that the target of this caller's request named, and the protocol value of the request's descriptor: a typed operation on the lease resolves and reports them.
	internal OperationActor? TargetActor { get; init; }

	internal string? TelemetryName { get; init; }

	// The redactor of the payloads of the protocol, resolved when the runner opened the lease: what records the operations of the lease redacts with it.
	internal IPayloadRedactor? PayloadRedactor { get; set; }

	// The decoded credentials of this caller's call, whose secrets the transcript of the lease masks.
	internal DeviceCredentials? Credentials { get; set; }

	/// <summary>Gets a value indicating whether each operation on the lease is one guarded attempt (<see cref="DeviceEndpointDescriptor.GuardEveryOperation"/>).</summary>
	internal bool GuardsEveryOperation { get; init; }

	/// <summary>Gets the fingerprint of the credentials of the lease, which the connection guards count an operation by.</summary>
	internal string CredentialFingerprint { get; init; } = string.Empty;

	// The transcript of the typed messages of the lease, or null when nothing records them. The end of the lease closes it.
	internal OperationTranscript? Transcript { get; set; }

	internal EndpointNetworkTransport NetworkTransport { get; init; }

	// The identifier that the spans of this lease carry; the identifier of a command-line session is that of its transcript.
	internal Guid SessionId { get; } = Guid.CreateVersion7();

	/// <summary>Gets the connection object of the package of the protocol. The lease owns it and disposes it.</summary>
	/// <typeparam name="T">The type of the connection, or a type that it implements.</typeparam>
	/// <returns>The connection.</returns>
	/// <exception cref="InvalidOperationException">The connection is not a <typeparamref name="T"/>.</exception>
	/// <exception cref="ObjectDisposedException">The lease was disposed.</exception>
	/// <exception cref="DeviceConnectionException">The lease was lost.</exception>
	public T Connection<T>()
		where T : class
	{
		ThrowIfUnusable();
		return _session.Connection as T ?? throw new InvalidOperationException(WRONG_CONNECTION_MESSAGE);
	}

	/// <inheritdoc/>
	/// <exception cref="DeviceUnsupportedException">The output is redacted (<see cref="NetTillerOptions.RedactCommandOutput"/>): a facility can hand out device text as the device printed it, so no provider is asked.</exception>
	public ValueTask<T?> GetCapabilityAsync<T>(CancellationToken cancellationToken = default)
		where T : class
	{
		ThrowIfUnusable();

		// Core cannot tell which facility reads from the device, so the rule is that of the command-line lease.
		return _redactsOutput
			? throw new DeviceUnsupportedException(CAPABILITIES_REFUSED_MESSAGE)
			: _session.Capabilities.GetAsync<T>(cancellationToken);
	}

	/// <summary>Ends the lease, and first the streams that were opened on it. The connection of a request with <see cref="DeviceEndpointRequest.Reuse"/> that is still good goes back to the pool with its facilities and its slot; any other has its facilities and then its connection closed and its slot given back.
	/// Then the transcript of the lease is closed, within the close timeout.
	/// It does not throw, and only the first call does anything.</summary>
	/// <returns>A task that ends when the connection is pooled, or when its slot is given back.</returns>
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		await EndStreamsAsync().ConfigureAwait(false);
		await _lostRegistration.DisposeAsync().ConfigureAwait(false);
		if (_giveBack is null)
		{
			await _session.DisposeAsync().ConfigureAwait(false);
		}
		else
		{
			bool reusable = Volatile.Read(ref _failed) == 0 && Volatile.Read(ref _lost) == 0 && Transcript?.HasFailed != true;
			await _giveBack(_session, reusable).ConfigureAwait(false);
		}

		// Last, so that a sink that hangs does not hold the slot of the device.
		if (Transcript is { } transcript)
		{
			await transcript.DisposeAsync().ConfigureAwait(false);
		}
	}

	// Answers false for a lease that is being disposed: the caller ends the stream itself.
	internal bool TryAttach(IAsyncDisposable stream, Task completion)
	{
		lock (_streamGate)
		{
			if (Volatile.Read(ref _disposed) != 0)
			{
				return false;
			}

			(_streams ??= []).Add(stream);
		}

		// A stream that has ended is forgotten, so that a lease which opens many does not keep them all.
		_ = completion.ContinueWith(
			ended =>
			{
				lock (_streamGate)
				{
					_ = _streams?.Remove(stream);
				}
			},
			CancellationToken.None,
			TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);
		return true;
	}

	private async ValueTask EndStreamsAsync()
	{
		IAsyncDisposable[] streams;
		lock (_streamGate)
		{
			streams = _streams is null ? [] : [.. _streams];
		}

		foreach (IAsyncDisposable stream in streams)
		{
			await stream.DisposeAsync().ConfigureAwait(false);
		}
	}

	// An operation that failed may have left the connection in an unknown state, so it is not pooled.
	internal void NoteFailure() => Volatile.Write(ref _failed, 1);

	private void OnLost()
	{
		// The token runs the callback once.
		Volatile.Write(ref _lost, 1);
		_ = _session.CutAsync();
		_onLost?.Invoke();
	}

	internal void ThrowIfUnusable()
	{
		ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
		if (Volatile.Read(ref _lost) != 0)
		{
			throw new DeviceConnectionException(DeviceSessionLease.LOST_MESSAGE);
		}

		// A lease does not go on without its transcript.
		Transcript?.ThrowIfFailed();
	}
}
