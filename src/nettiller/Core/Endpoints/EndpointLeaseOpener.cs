// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the endpoint model is experimental; NetTiller.Core implements it
#pragma warning disable GBNP0005 // the neutral channel contract

using System.Collections.Concurrent;

using GoldBull.NetTiller.Core.Capabilities;
using GoldBull.NetTiller.Core.Sessions;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// Opens the lease of an endpoint: it resolves the identity of the device, checks the credentials, takes the slot of the pool of the protocol, and runs the connect delegate of the request under the connection guards and the connect retry.
/// </summary>
/// <remarks>
/// <para>
/// It follows the open of a command-line session, with these differences: the port is that of the target or of the protocol and never <see cref="NetTillerOptions.Port"/>, the lease counts in the group of the protocol (<see cref="EndpointLeaseKey"/>), and the
/// connect step is the delegate of the package. It runs no operation filter; the caller of the opener does.
/// </para>
/// <para>
/// One instance serves one credential domain: its options, its credential provider, its secret decoders and its session protocol, which carries the channels of the protocols that ride on one.
/// </para>
/// </remarks>
internal sealed class EndpointLeaseOpener : IAsyncDisposable
{
	internal const string NOT_VALID_MESSAGE = "The endpoint request is not valid: ";

	internal const string SECRET_REFUSED_MESSAGE =
		"The credentials hold a kind of secret that the protocol of this endpoint does not accept. Supply credentials with the kinds in DeviceEndpointDescriptor.AcceptedSecrets only.";

	internal const string SECRET_REQUIRED_MESSAGE =
		"Endpoint authentication is not configured. Supply a secret of a kind in DeviceEndpointDescriptor.AcceptedSecrets with DeviceTarget.Credentials or an IDeviceCredentialProvider.";

	internal const string NO_CONNECTION_MESSAGE = "The connect delegate of the endpoint returned no connection.";

	private readonly NetTillerOptions _options;

	private readonly EndpointPoolOptions _pools;

	private readonly DeviceDriverRegistry _registry;

	private readonly IDeviceSessionFactory _sessions;

	private readonly IDeviceLeaseCoordinator _leases;

	private readonly NetTillerTelemetry _telemetry;

	private readonly TimeProvider _timeProvider;

	private readonly IConnectRetryPolicy _connectRetry;

	private readonly string? _serviceKey;

	private readonly TransportDescriptor? _transport;

	private readonly IDeviceCredentialProvider? _credentialProvider;

	private readonly SecretDecoders _secretDecoders;

	private readonly ISecretsContributor[] _secretsContributors;

	private readonly IActorProvider? _actorProvider;

	private readonly ConnectionGuardChain? _connectionGuards;

	private readonly IDeviceCapabilityRegistry _capabilities;

	private readonly ILogger? _logger;

	private readonly IFailureClassifier? _failureClassifier;

	private readonly EndpointPool _pool;

	private readonly EndpointIdentityTracker _identities;

	// The protocols whose missing channel was reported: it is a matter of the registrations, so once says it.
	private readonly ConcurrentDictionary<string, bool> _withoutChannel = new(StringComparer.Ordinal);

	internal EndpointLeaseOpener(
		NetTillerOptions options,
		EndpointPoolOptions pools,
		DeviceDriverRegistry registry,
		IDeviceSessionFactory sessions,
		IDeviceLeaseCoordinator leases,
		NetTillerTelemetry telemetry,
		TimeProvider timeProvider,
		IConnectRetryPolicy connectRetry,
		string? serviceKey = null,
		TransportDescriptor? transport = null,
		IDeviceCredentialProvider? credentialProvider = null,
		SecretDecoders? secretDecoders = null,
		IActorProvider? actorProvider = null,
		IEnumerable<IConnectionGuard>? connectionGuards = null,
		IFailureClassifier? failureClassifier = null,
		IDeviceCapabilityRegistry? capabilities = null,
		ILogger? logger = null,
		EndpointIdentityTracker? identities = null,
		IEnumerable<ISecretsContributor>? secretsContributors = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(pools);
		ArgumentNullException.ThrowIfNull(registry);
		ArgumentNullException.ThrowIfNull(sessions);
		ArgumentNullException.ThrowIfNull(leases);
		ArgumentNullException.ThrowIfNull(telemetry);
		ArgumentNullException.ThrowIfNull(timeProvider);
		ArgumentNullException.ThrowIfNull(connectRetry);

		_options = options;
		_pools = pools;
		_registry = registry;
		_sessions = sessions;
		_leases = leases;
		_telemetry = telemetry;
		_timeProvider = timeProvider;
		_connectRetry = connectRetry;
		_serviceKey = serviceKey;
		_transport = transport;
		_credentialProvider = credentialProvider;
		_secretDecoders = secretDecoders ?? SecretDecoders.None;
		_secretsContributors = [.. secretsContributors ?? []];
		_actorProvider = actorProvider;
		IConnectionGuard[] guards = [.. connectionGuards ?? []];
		_connectionGuards = guards.Length == 0 ? null : new ConnectionGuardChain(guards, timeProvider, options.SessionCloseTimeout, logger, failureClassifier, options.GovernanceCallTimeout);
		_capabilities = capabilities ?? ServiceProviderCapabilityRegistry.None;
		_logger = logger;
		_failureClassifier = failureClassifier;
		_identities = identities ?? EndpointIdentityTracker.Shared;
		_pool = new EndpointPool(pools.PoolIdleTimeout, timeProvider, telemetry.HealthCounters);
	}

	/// <summary>Resolves the endpoint of a request and opens its lease, as an operation of the kind <see cref="DeviceOperationKind.Open"/>.</summary>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the slot and the connect.</param>
	/// <returns>A task that returns the lease, which the caller disposes.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The request or its protocol description is not valid.</exception>
	/// <exception cref="DeviceUnsupportedException">No device type is configured, or the credentials hold a kind of secret that the protocol does not accept.</exception>
	/// <exception cref="DeviceAuthenticationException">A user name or a secret that the protocol needs is missing.</exception>
	/// <exception cref="DeviceBusyException">No slot became free in time, or a connection guard refused the attempt.</exception>
	/// <remarks>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</remarks>
	internal Task<DeviceEndpointLease> OpenAsync(DeviceEndpointRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		cancellationToken.ThrowIfCancellationRequested();

		ResolvedEndpoint endpoint = Resolve(request);
		return OpenAsync(CreateContext(DeviceOperationKind.Open, request, endpoint), endpoint, request, cancellationToken);
	}

	/// <summary>Checks a request and resolves where it goes: the port, the identity of the device and the key of the lease. Nothing is asked of the device, a vault or a coordinator.</summary>
	/// <param name="request">The request.</param>
	/// <returns>The endpoint.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The request or its protocol description is not valid.</exception>
	/// <exception cref="DeviceUnsupportedException">No device type is configured.</exception>
	internal ResolvedEndpoint Resolve(DeviceEndpointRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.Target);
		ArgumentNullException.ThrowIfNull(request.Descriptor);
		ArgumentNullException.ThrowIfNull(request.Connect);

		DeviceEndpointDescriptor descriptor = request.Descriptor;
		IReadOnlyList<string> problems = [.. request.Validate(), .. descriptor.Problems()];
		if (problems.Count > 0)
		{
			throw new ArgumentException(NOT_VALID_MESSAGE + string.Join(" ", problems), nameof(request));
		}

		DeviceTarget target = request.Target;
		string host = target.Host!.Trim();
		int port = target.Port ?? descriptor.DefaultPort;
		string? deviceKey = DeviceIdentity.Normalize(target.DeviceKey);
		string deviceType = (string.IsNullOrWhiteSpace(target.DeviceType) ? _options.DeviceType : target.DeviceType)?.Trim() is { Length: > 0 } configured
			? configured
			: throw new DeviceUnsupportedException(DeviceConnectionResolver.DEVICE_TYPE_REQUIRED_MESSAGE);
		string identity = DeviceIdentity.KeyOf(host, port, deviceKey);
		string key = EndpointLeaseKey.Compose(identity, EndpointLeaseKey.GroupOf(request.PoolGroup, descriptor));
		return new ResolvedEndpoint(descriptor.Key, host, port, identity, key, deviceType, deviceKey, _serviceKey);
	}

	/// <summary>Makes the context that the filters and the guards see for a call on an endpoint.</summary>
	/// <param name="kind">The kind of the call.</param>
	/// <param name="request">The request.</param>
	/// <param name="endpoint">The endpoint that <see cref="Resolve"/> returned for the request.</param>
	/// <returns>The context, with the key of the protocol as its protocol and its transport.</returns>
	internal DeviceOperationContext CreateContext(DeviceOperationKind kind, DeviceEndpointRequest request, ResolvedEndpoint endpoint)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(endpoint);

		return new DeviceOperationContext(kind, endpoint.Host, endpoint.Port, endpoint.DeviceType, endpoint.Identity, endpoint.DeviceKey, _serviceKey, endpoint.Protocol, commandCount: 0, ActorResolver.Resolve(request.Target.Actor, _actorProvider))
		{
			Protocol = endpoint.Protocol,
			FailureSecrets = SecretsOf(request.Target.Credentials),
			TelemetryName = request.Descriptor.EffectiveTelemetryName,
			NetworkTransport = request.Descriptor.NetworkTransport,
		};
	}

	/// <summary>Opens the lease of a resolved endpoint for a context that the caller made and ran its filters on.</summary>
	/// <param name="context">The context of the call, from <see cref="CreateContext"/>.</param>
	/// <param name="endpoint">The endpoint, from <see cref="Resolve"/>.</param>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the slot and the connect.</param>
	/// <returns>A task that returns the lease, which the caller disposes.</returns>
	/// <remarks>
	/// <para>The credentials are those of the target, else of the credential provider, else of the options, as for a command-line call. They are checked before they are decoded, so a refused call asks no vault and takes no slot.</para>
	/// <para>
	/// A request with <see cref="DeviceEndpointRequest.Reuse"/> is served an idle connection of the same key when the pool has one, and no guard is asked, as for a pooled session. An idle connection that holds the only free slot of a caller that it cannot
	/// serve is closed for that caller.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	internal async Task<DeviceEndpointLease> OpenAsync(DeviceOperationContext context, ResolvedEndpoint endpoint, DeviceEndpointRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(endpoint);
		ArgumentNullException.ThrowIfNull(request);
		cancellationToken.ThrowIfCancellationRequested();

		DeviceEndpointDescriptor descriptor = request.Descriptor;
		DeviceCredentials? source = request.Target.Credentials;
		if (source is null && _credentialProvider is not null)
		{
			source = await _credentialProvider.GetCredentialsAsync(request.Target, cancellationToken).ConfigureAwait(false);
		}

		// The key file of the options signs in the connection that carries a channel; a connect delegate is given credentials, and no file.
		string? keyPath = source is null && descriptor.Carrier == EndpointCarrier.Channel ? _options.PrivateKeyPath : null;
		source ??= new DeviceCredentials(_options.Username, _options.Password, _options.PrivilegedModeSecret, _options.PrivateKey, _options.PrivateKeyPassphrase);
		context.FailureSecrets = SecretsOf(source);
		CheckCredentials(descriptor, source, keyPath);
		DeviceCredentials credentials = await EndpointCredentials.ResolveAsync(source, _secretDecoders, cancellationToken).ConfigureAwait(false);
		context.FailureSecrets = SecretsOf(credentials);
		string fingerprint = CredentialFingerprints.Of(credentials, keyPath);
		EndpointPoolKey? poolKey = request.Reuse
			? new EndpointPoolKey(endpoint.Identity.ToUpperInvariant(), endpoint.Protocol, endpoint.DeviceType, fingerprint, EndpointLeaseKey.GroupOf(request.PoolGroup, descriptor))
			: null;

		if (poolKey is { } wanted && await _pool.TryTakeAsync(wanted).ConfigureAwait(false) is { } idle)
		{
			return Lend(idle, request, credentials, fingerprint);
		}

		// As for a command-line call: an open and a connection test have their span from the pipeline, and any other call has a connect span of its own over the claim of the slot and the connect.
		using NetTillerOperationScope? scope = context.Kind is DeviceOperationKind.TestConnection or DeviceOperationKind.Open
			? null
			: _telemetry.StartOperation(
				NetTillerOperation.Connect,
				new NetTillerOperationContext(
					endpoint.Host, endpoint.Port, endpoint.DeviceType, endpoint.Protocol, SessionId: null, _serviceKey, descriptor.EffectiveTelemetryName, descriptor.NetworkTransport,
					EndpointProtocol: endpoint.Protocol, ConnectStepOfAnOperation: true),
				_logger);
		DeviceLease? slot = null;
		EndpointSession session;
		try
		{
			// While the caller asks for the slot, a connection that comes back under its key is closed; one that came back before is found idle by the claim, which closes it when it holds the slot.
			using (_pool.BeginWait(endpoint.PoolKey))
			{
				slot = await AcquireSlotAsync(LeaseRequestOf(request, endpoint), cancellationToken).ConfigureAwait(false);
			}

			session = await ConnectAsync(context, endpoint, request, credentials, keyPath, fingerprint, slot, scope, cancellationToken).ConfigureAwait(false);
			scope?.Succeeded();
		}
		catch (Exception ex)
		{
			scope?.Failed(ex, _failureClassifier, context.FailureSecrets);
			if (slot is not null)
			{
				await slot.DisposeAsync().ConfigureAwait(false);
			}

			throw;
		}

		if (poolKey is not { } key)
		{
			return Lend(endpoint, request, credentials, fingerprint, slot, session, static (open, _) => open.DisposeAsync());
		}

		_pool.Opened();
		return Lend(new PooledEndpoint(key, endpoint, slot, session), request, credentials, fingerprint);
	}

	/// <summary>Closes the idle connections of the pool. A lease that is disposed afterwards closes its connection.</summary>
	/// <returns>A task that ends when the idle connections are closed. It does not throw.</returns>
	// What the text of a failure is masked with before it leaves the process: the secrets of the domain and, when they are known, of the call.
	internal Func<SecretMasker> SecretsOf(DeviceCredentials? credentials) => SecretMasker.Deferred(_options, _secretsContributors, credentials);

	public ValueTask DisposeAsync() => _pool.DisposeAsync();

	private DeviceEndpointLease Lend(PooledEndpoint pooled, DeviceEndpointRequest request, DeviceCredentials credentials, string fingerprint) =>
		Lend(pooled.Endpoint, request, credentials, fingerprint, pooled.Slot, pooled.Session, (_, reusable) => _pool.ReturnAsync(pooled, reusable));

	// The lease of one caller over an open connection, counted while the caller holds it.
	private DeviceEndpointLease Lend(ResolvedEndpoint endpoint, DeviceEndpointRequest request, DeviceCredentials credentials, string fingerprint, DeviceLease slot, EndpointSession session, Func<EndpointSession, bool, ValueTask> giveBack)
	{
		string deviceType = endpoint.DeviceType;
		string protocol = request.Descriptor.EffectiveTelemetryName;
		_telemetry.LeaseHeld(deviceType);
		_telemetry.EndpointOpened(protocol);
		_telemetry.HealthCounters.Protocols.EndpointOpened(endpoint.Protocol);
		Action? forget = endpoint.DeviceKey is null ? _identities.Open(endpoint.Host, endpoint.Identity, _logger) : null;
		return new DeviceEndpointLease(
			endpoint,
			session,
			slot.FenceToken,
			(open, reusable) =>
			{
				_telemetry.LeaseReleased(deviceType);
				_telemetry.EndpointClosed(protocol);
				_telemetry.HealthCounters.Protocols.EndpointClosed(endpoint.Protocol);
				forget?.Invoke();
				return giveBack(open, reusable);
			},
			() => OnLeaseLost(deviceType),
			_options.RedactCommandOutput,
			slot.LostToken)
		{
			TargetActor = request.Target.Actor,
			Credentials = credentials,
			CredentialFingerprint = fingerprint,
			GuardsEveryOperation = request.Descriptor.GuardEveryOperation,
			TelemetryName = protocol,
			NetworkTransport = request.Descriptor.NetworkTransport,
		};
	}

	// As for a command-line call that never uses the pool: when idle connections hold slots of the key, a claim without waiting comes first, and they are closed only when it is refused.
	private async ValueTask<DeviceLease> AcquireSlotAsync(DeviceLeaseRequest request, CancellationToken cancellationToken)
	{
		if (_pool.HasIdleOf(request.Key))
		{
			try
			{
				return await _leases.AcquireAsync(request with { WaitTimeout = TimeSpan.Zero, IsProbe = true }, cancellationToken).ConfigureAwait(false);
			}
			catch (DeviceBusyException)
			{
				await _pool.CloseIdleOfAsync(request.Key).AsTask().WaitAsync(cancellationToken).ConfigureAwait(false);
			}
		}

		return await _leases.AcquireAsync(request, cancellationToken).ConfigureAwait(false);
	}

	// The rules of the command-line check, over the kinds of secret that an endpoint can have: a kind that the protocol cannot use is refused instead of being ignored.
	private static void CheckCredentials(DeviceEndpointDescriptor descriptor, DeviceCredentials credentials, string? keyPath)
	{
		if (descriptor.RequiresUsername && string.IsNullOrWhiteSpace(credentials.Username))
		{
			throw new DeviceAuthenticationException(DeviceConnectionResolver.USER_NAME_REQUIRED_MESSAGE);
		}

		if (descriptor.AcceptedSecrets == TransportSecretKinds.None)
		{
			return;
		}

		TransportSecretKinds held = TransportSecretKinds.None;
		if (!string.IsNullOrEmpty(credentials.Password))
		{
			held |= TransportSecretKinds.Password;
		}

		if (!string.IsNullOrEmpty(credentials.PrivateKey) || !string.IsNullOrEmpty(keyPath))
		{
			held |= TransportSecretKinds.PrivateKey;
		}

		if (!string.IsNullOrEmpty(credentials.Token))
		{
			held |= TransportSecretKinds.Token;
		}

		if (!string.IsNullOrEmpty(credentials.ClientCertificatePem) || !string.IsNullOrEmpty(credentials.ClientCertificateKeyPem))
		{
			held |= TransportSecretKinds.ClientCertificate;
		}

		if ((held & ~descriptor.AcceptedSecrets) != TransportSecretKinds.None)
		{
			throw new DeviceUnsupportedException(SECRET_REFUSED_MESSAGE);
		}

		if (held == TransportSecretKinds.None)
		{
			throw new DeviceAuthenticationException(SECRET_REQUIRED_MESSAGE);
		}
	}

	private DeviceLeaseRequest LeaseRequestOf(DeviceEndpointRequest request, ResolvedEndpoint endpoint)
	{
		string group = EndpointLeaseKey.GroupOf(request.PoolGroup, request.Descriptor);
		return new DeviceLeaseRequest
		{
			Key = endpoint.PoolKey,
			Slots = 1,
			Capacity = EndpointLeaseKey.CapacityOf(_options, _pools, request.Descriptor, group),
			WaitTimeout = _options.SessionAcquireTimeout,
			Ttl = DeviceLeaseRequest.DefaultTtl,
			FailurePolicy = request.FailOpenOnLeaseStoreFailure ? DeviceLeaseFailurePolicy.FailOpen : DeviceLeaseFailurePolicy.FailClosed,
		};
	}

	// As for a command-line connect: every attempt is asked of the guards first, and it is repeated after a transient failure when the retry policy allows more than one.
	private Task<EndpointSession> ConnectAsync(
		DeviceOperationContext context, ResolvedEndpoint endpoint, DeviceEndpointRequest request, DeviceCredentials credentials, string? keyPath, string fingerprint, DeviceLease slot, NetTillerOperationScope? scope, CancellationToken cancellationToken)
	{
		Func<CancellationToken, Task<EndpointSession>> attempt = token => ConnectOnceAsync(endpoint, request, credentials, keyPath, slot, token);
		if (_connectionGuards is { } guards)
		{
			Func<CancellationToken, Task<EndpointSession>> connect = attempt;
			PolicyContext operation = PolicyContext.From(context);
			int maxAttempts = Math.Max(_connectRetry.MaxAttempts, 1);
			int number = 0;

			// A protocol that keeps no connection state is limited operation by operation, and a connect of it that succeeds says nothing about the device: it must not take a token nor clear a circuit or a lockout count, so the guards are told
			// that it was not an attempt. A connect that fails is counted, and a connection test, which has no operation, is judged as the connect it is.
			bool successCounts = !request.Descriptor.GuardEveryOperation || context.Kind is DeviceOperationKind.TestConnection;
			attempt = token => guards.ConnectAsync(
				new ConnectionAttempt { Operation = operation, Number = ++number, MaxAttempts = maxAttempts, Purpose = ConnectionPurpose.Endpoint, CredentialFingerprint = fingerprint, Protocol = operation.Protocol },
				connect,
				successCounts,
				token);
		}

		return _connectRetry.MaxAttempts <= 1
			? attempt(cancellationToken)
			: ConnectRetryLoop.RunAsync(_connectRetry, _timeProvider, attempt, ConnectRetryLoop.CreateObserver(_connectRetry, _telemetry, endpoint.DeviceType, scope?.Activity, _logger, cancellationToken), cancellationToken);
	}

	/// <summary>Runs one operation of a protocol that keeps no connection state as the one attempt that the connection guards judge.</summary>
	/// <typeparam name="T">What the operation returns.</typeparam>
	/// <param name="context">The context of the operation.</param>
	/// <param name="fingerprint">The fingerprint of the credentials of the lease.</param>
	/// <param name="operation">The work; it is called only when every guard allowed the attempt.</param>
	/// <param name="cancellationToken">A token to observe while the guards decide and the work runs.</param>
	/// <returns>A task that returns what <paramref name="operation"/> returned.</returns>
	/// <exception cref="DeviceBusyException">A guard refused the attempt.</exception>
	/// <exception cref="DeviceAuthenticationException">A guard refused the attempt to protect the account from a lockout.</exception>
	/// <remarks>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</remarks>
	internal Task<T> GuardOperationAsync<T>(DeviceOperationContext context, string fingerprint, Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
	{
		if (_connectionGuards is not { } guards)
		{
			return operation(cancellationToken);
		}

		PolicyContext policy = PolicyContext.From(context);
		ConnectionAttempt attempt = new() { Operation = policy, Number = 1, MaxAttempts = 1, Purpose = ConnectionPurpose.Endpoint, CredentialFingerprint = fingerprint, Protocol = policy.Protocol };
		return guards.ConnectAsync(attempt, operation, cancellationToken);
	}

	// One attempt. What it opened is closed again when it fails.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The lease of the endpoint owns the facilities and disposes them; a failed attempt disposes them here.")]
	private async Task<EndpointSession> ConnectOnceAsync(ResolvedEndpoint endpoint, DeviceEndpointRequest request, DeviceCredentials credentials, string? keyPath, DeviceLease slot, CancellationToken cancellationToken)
	{
		DeviceEndpointDescriptor descriptor = request.Descriptor;
		BoundedCloser closer = new(_options.SessionCloseTimeout, _timeProvider, _logger, endpoint.Host, endpoint.Port, endpoint.DeviceType, _telemetry.Metrics.SessionDisposeAbandoned);
		DeviceFileConnection? carrier = null;
		LeaseCapabilities? capabilities = null;
		try
		{
			carrier = descriptor.Carrier == EndpointCarrier.Channel ? await OpenCarrierAsync(endpoint, credentials, keyPath, cancellationToken).ConfigureAwait(false) : null;
			capabilities = new LeaseCapabilities(
				_capabilities,
				endpoint.DeviceType,
				descriptor.ToTransportDescriptor(),
				carrier?.Transport ?? InertDeviceTransport.Instance,
				closer,
				new LeaseEvents(_telemetry, _logger, endpoint.DeviceType),
				endpoint,
				_logger,
				_timeProvider);

			IDeviceChannelProvider? channels = carrier is null ? null : await capabilities.GetAsync<IDeviceChannelProvider>(cancellationToken).ConfigureAwait(false);
			if (channels is null && descriptor.Carrier == EndpointCarrier.Channel)
			{
				ReportNoChannel(endpoint);
			}

			DeviceEndpointConnectContext context = new(endpoint, credentials, channels, _options.ConnectionTimeout, _timeProvider, _logger ?? NullLogger.Instance);
			DeviceEndpointConnection? connection = await request.Connect(context, cancellationToken).ConfigureAwait(false);
			if (connection?.Connection is null || connection.Info is null)
			{
				if (connection?.Connection is { } orphan)
				{
					_ = await closer.RunAsync(() => orphan.DisposeAsync().AsTask()).ConfigureAwait(false);
				}

				throw new InvalidOperationException(NO_CONNECTION_MESSAGE);
			}

			return new EndpointSession(connection.Connection, connection.Info, capabilities, closer, () => slot.DisposeAsync(), carrier);
		}
		catch
		{
			if (capabilities is not null)
			{
				await capabilities.DisposeAsync().ConfigureAwait(false);
			}

			if (carrier is not null)
			{
				await carrier.DisposeAsync().ConfigureAwait(false);
			}

			throw;
		}
	}

	// The connection without a shell of the session protocol of the domain, as a file transfer opens it, or null when the domain has none to offer.
	private async Task<DeviceFileConnection?> OpenCarrierAsync(ResolvedEndpoint endpoint, DeviceCredentials credentials, string? keyPath, CancellationToken cancellationToken)
	{
		if (_transport is null
			|| _sessions is not IDeviceFileConnectionFactory connections
			|| !_registry.RequireProtocol(endpoint.DeviceType, _transport).SupportsShelllessConnection)
		{
			return null;
		}

		DeviceConnectionOptions connection = new()
		{
			Host = endpoint.Host,
			Port = endpoint.Port,
			DeviceType = endpoint.DeviceType,
			Username = credentials.Username,
			Password = credentials.Password,
			PrivateKey = credentials.PrivateKey,
			PrivateKeyPath = keyPath,
			PrivateKeyPassphrase = credentials.PrivateKeyPassphrase,
			ConnectionTimeout = _options.ConnectionTimeout,
			SessionCloseTimeout = _options.SessionCloseTimeout,
			MaxBufferedOutputLength = _options.MaxBufferedOutputLength,
			TimeProvider = _timeProvider,
			Logger = _logger ?? NullLogger.Instance,
			MeterFactory = _telemetry.Metrics.MeterFactory,
			DriverRegistry = _registry,
			Transport = _transport,
			OnSessionCloseAbandoned = _telemetry.Metrics.SessionDisposeAbandoned,
		};
		return await connections.ConnectFileChannelAsync(connection, cancellationToken).ConfigureAwait(false);
	}

	private void ReportNoChannel(ResolvedEndpoint endpoint)
	{
		if (_logger is not null && _withoutChannel.TryAdd(endpoint.Protocol, true))
		{
			NetTillerLog.EndpointChannelUnavailable(_logger, endpoint.Protocol, NetTillerTagValues.DeviceType(endpoint.DeviceType));
		}
	}

	private void OnLeaseLost(string deviceType)
	{
		_telemetry.LeaseLost(deviceType);
		if (_logger is not null)
		{
			NetTillerLog.DeviceLeaseLost(_logger, NetTillerTagValues.DeviceType(deviceType));
		}
	}
}
