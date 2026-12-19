// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// A <see cref="NetTillerClient"/> over the production session factory and scripted Linux devices, with the doubles that let a test see what the client did.
/// </summary>
/// <remarks>
/// <para>
/// The client is built as the container builds it, from the same parts: the options of one credential domain, the driver registry, a <see cref="DeviceSessionFactory"/> over one scripted transport factory
/// registered as <c>ssh</c>, an in-process lease coordinator (wrapped by a <see cref="RecordingLeaseCoordinator"/>), the telemetry on a private meter factory, and the filters a test gives. Everything that
/// reports an event writes it to <see cref="Events"/>, in the order it happened.
/// </para>
/// <para>
/// The options start as a Linux device with a user and a password, one session per device, and no wait for a busy device; the callback of the constructor changes them.
/// </para>
/// </remarks>
internal sealed class ClientRig : IDisposable
{
	/// <summary>The host the tests address; it is also the <c>server.address</c> of the spans.</summary>
	public const string HOST = "device.example.com";

	private readonly TelemetryMeterFactory _meters = new();

	/// <summary>Initializes a new instance of the <see cref="ClientRig"/> class.</summary>
	/// <param name="configure">Changes the options of the credential domain.</param>
	/// <param name="credentials">The credential provider of the domain, or <see langword="null"/>.</param>
	/// <param name="filters">The operation filters, outermost first.</param>
	/// <param name="logger">The logger of the client, or <see langword="null"/>.</param>
	/// <param name="registry">The driver registry; the built-in one when <see langword="null"/>.</param>
	/// <param name="serviceKey">The service key of the credential domain, or <see langword="null"/> for the default one.</param>
	/// <param name="leases">The coordinator that decides; a new in-process one when <see langword="null"/>.</param>
	/// <param name="parser">The output parser of the domain, or <see langword="null"/>.</param>
	/// <param name="sessions">A session factory to use instead of the production one.</param>
	/// <param name="eventLog">The log the doubles write to; a new one when <see langword="null"/>.</param>
	/// <param name="time">The fake clock; a new one when <see langword="null"/>.</param>
	/// <param name="transcriptSink">The sink of the transcripts of the sessions; the one of <see cref="NetTillerOptions.SessionLogDirectory"/> when <see langword="null"/>.</param>
	/// <param name="detector">The detector of device types, or <see langword="null"/> for the one over the registry.</param>
	/// <param name="capabilities">The capability providers a leased session asks for its facilities, or <see langword="null"/> for none.</param>
	/// <param name="policies">The command policies the client checks next to the preflight, in registration order, or <see langword="null"/> for none.</param>
	/// <param name="secretDecoders">The secret decoders of the credential domain, or <see langword="null"/> for none.</param>
	/// <param name="transport">The descriptor of the session protocol of the credential domain; the SSH-like one, as the scripted transport factory is registered as <c>ssh</c>, when <see langword="null"/>.</param>
	/// <param name="actors">The provider of the actor of a call whose target and ambient scope name none, or <see langword="null"/> for none.</param>
	/// <param name="writeGate">The gate that judges the text every session of the client writes for its caller, or <see langword="null"/> for none.</param>
	/// <param name="connectionGuards">The guards that decide whether a connection may be made, in registration order, or <see langword="null"/> for none.</param>
	/// <param name="fileTransferProviders">The file channels that a transfer asks for, in registration order, or <see langword="null"/> for none.</param>
	/// <param name="connectRetry">The connect retry policy of the credential domain; the policy of the core, which allows one attempt, when <see langword="null"/>.</param>
	public ClientRig(
		Action<NetTillerOptions>? configure = null,
		IDeviceCredentialProvider? credentials = null,
		IEnumerable<INetTillerOperationFilter>? filters = null,
		ILogger? logger = null,
		DeviceDriverRegistry? registry = null,
		string? serviceKey = null,
		IDeviceLeaseCoordinator? leases = null,
		ICliOutputParser? parser = null,
		IDeviceSessionFactory? sessions = null,
		EventLog? eventLog = null,
		ManualTimeProvider? time = null,
		ISessionTranscriptSink? transcriptSink = null,
		IDeviceTypeDetector? detector = null,
		IDeviceCapabilityRegistry? capabilities = null,
		IEnumerable<ICommandPolicy>? policies = null,
		SecretDecoders? secretDecoders = null,
		TransportDescriptor? transport = null,
		IActorProvider? actors = null,
		ISessionWriteGate? writeGate = null,
		IEnumerable<IConnectionGuard>? connectionGuards = null,
		IEnumerable<IDeviceCapabilityProvider<IFileTransferProvider>>? fileTransferProviders = null,
		IConnectRetryPolicy? connectRetry = null)
	{
		Events = eventLog ?? new EventLog();
		Time = time ?? new ManualTimeProvider();
		Observation = MeterObservation.Of(_meters);
		Telemetry = new NetTillerTelemetry(_meters, Time);
		Options = new NetTillerOptions
		{
			DeviceType = "linux",
			Username = "netops",
			Password = TestSessions.PASSWORD,
			MaxConcurrentSessionsPerDevice = 1,
			SessionAcquireTimeout = TimeSpan.Zero,
		};
		configure?.Invoke(Options);

		Transports = new ScriptedTransportFactory(TestProtocols.SSH, Time, Events)
		{
			ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"],
		};
		Sessions = sessions ?? new DeviceSessionFactory([Transports]);
		InProcess = leases is null ? new InProcessDeviceLeaseCoordinator(Time) : null;
		Leases = new RecordingLeaseCoordinator(leases ?? InProcess!, Events);
		DeviceDriverRegistry drivers = registry ?? AllDrivers.Registry;
		Client = new NetTillerClient(
			Options,
			serviceKey,
			drivers,
			Sessions,
			Leases,
			new IdleSessionRegistry(),
			Telemetry,
			Time,
			detector ?? new SignatureDeviceTypeDetector(drivers, Time),
			HostNormalizer.Instance,
			connectRetry ?? SingleAttemptConnectRetryPolicy.Instance,
			filters,
			logger,
			parser,
			credentials,
			fileTransferProviders: fileTransferProviders,
			transcriptSink: transcriptSink,
			capabilities: capabilities,
			commandPolicies: policies,
			secretDecoders: secretDecoders,
			transport: transport ?? TransportDescriptor.ForSshLike(),
			actorProvider: actors,
			writeGate: writeGate,
			connectionGuards: connectionGuards);
	}

	/// <summary>Gets the log of the events the doubles reported, in order.</summary>
	public EventLog Events { get; }

	/// <summary>Gets the fake clock of the client, the sessions and the coordinator.</summary>
	public ManualTimeProvider Time { get; }

	/// <summary>Gets what the meters of the client published.</summary>
	public MeterObservation Observation { get; }

	/// <summary>Gets the telemetry of the client.</summary>
	public NetTillerTelemetry Telemetry { get; }

	/// <summary>Gets the options of the credential domain.</summary>
	public NetTillerOptions Options { get; }

	/// <summary>Gets the transport factory registered as <c>ssh</c>.</summary>
	public ScriptedTransportFactory Transports { get; }

	/// <summary>Gets the session factory of the client.</summary>
	public IDeviceSessionFactory Sessions { get; }

	/// <summary>Gets the in-process coordinator behind <see cref="Leases"/>, or <see langword="null"/> when a test supplied its own.</summary>
	public InProcessDeviceLeaseCoordinator? InProcess { get; }

	/// <summary>Gets the coordinator the client uses.</summary>
	public RecordingLeaseCoordinator Leases { get; }

	/// <summary>Gets the client under test.</summary>
	public NetTillerClient Client { get; }

	/// <summary>Gets a target for <see cref="HOST"/>.</summary>
	public static DeviceTarget Target { get; } = new(HOST);

	/// <inheritdoc/>
	public void Dispose()
	{
		Client.Dispose();
		Observation.Dispose();
		_meters.Dispose();
	}
}

/// <summary>
/// A connect retry policy for the tests of the client: it repeats a failure of the connection that the failure data calls transient, waits an initial delay that doubles up to a maximum without jitter, and hands out the observer
/// a test sets, so a test can see what the client asked of the hook.
/// </summary>
/// <param name="maxAttempts">The most attempts the connect step makes.</param>
/// <param name="initialDelay">The wait after the first failed attempt.</param>
/// <param name="maxDelay">The longest wait between two attempts.</param>
internal sealed class TestConnectRetryPolicy(int maxAttempts, TimeSpan initialDelay, TimeSpan maxDelay) : IConnectRetryPolicy
{
	private readonly List<ObserverRequest> _requests = [];

	/// <summary>Gets or sets the observer the hook returns; <see langword="null"/> (the default of the interface) when a test sets none.</summary>
	public IConnectRetryObserver? Observer { get; set; }

	/// <summary>Gets or sets the failure the hook throws when the client asks it for the observer; <see langword="null"/> (the hook returns the observer) when a test sets none.</summary>
	public Exception? CreateObserverFailure { get; set; }

	/// <summary>Gets or sets what the hook does before it throws <see cref="CreateObserverFailure"/>, for example cancel the token of the call; <see langword="null"/> when a test sets none.</summary>
	public Action? BeforeCreateObserverFailure { get; set; }

	/// <summary>Gets what the client passed to the hook, once per call that asked for an observer, in order.</summary>
	public IReadOnlyList<ObserverRequest> Requests => _requests;

	/// <inheritdoc/>
	public int MaxAttempts => maxAttempts;

	/// <summary>Creates a policy that waits 100 milliseconds after the first failed attempt and doubles the wait up to one second.</summary>
	/// <param name="attempts">The most attempts the connect step makes.</param>
	/// <returns>The policy.</returns>
	public static TestConnectRetryPolicy Backoff(int attempts) => new(attempts, TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(1));

	/// <summary>Creates a policy that never waits.</summary>
	/// <param name="attempts">The most attempts the connect step makes.</param>
	/// <returns>The policy.</returns>
	public static TestConnectRetryPolicy Immediate(int attempts) => new(attempts, TimeSpan.Zero, TimeSpan.Zero);

	/// <inheritdoc/>
	public bool IsTransient(Exception exception) =>
		exception is NetTillerException { IsRetriable: true, FailureKind: NetTillerFailureKind.ConnectFailed or NetTillerFailureKind.ConnectTimeout };

	/// <inheritdoc/>
	public TimeSpan DelayAfter(int attempt, Exception failure) =>
		TimeSpan.FromMilliseconds(Math.Min(initialDelay.TotalMilliseconds * Math.Pow(2, attempt - 1), maxDelay.TotalMilliseconds));

	/// <inheritdoc/>
	public IConnectRetryObserver? CreateObserver(NetTillerTelemetry telemetry, string deviceType, Activity? span, ILogger? logger)
	{
		_requests.Add(new ObserverRequest(telemetry, deviceType, span, logger, Activity.Current));
		if (CreateObserverFailure is not { } failure)
		{
			return Observer;
		}

		BeforeCreateObserverFailure?.Invoke();
		throw failure;
	}
}

/// <summary>What the client passed to <see cref="IConnectRetryPolicy.CreateObserver"/>.</summary>
/// <param name="Telemetry">The telemetry of the client.</param>
/// <param name="DeviceType">The device type of the call.</param>
/// <param name="Span">The connect span of the call, or <see langword="null"/>.</param>
/// <param name="Logger">The logger of the client, or <see langword="null"/>.</param>
/// <param name="Current">The current activity at the moment of the request, which is where a probe's connect span is found when the call hands none.</param>
internal sealed record ObserverRequest(NetTillerTelemetry Telemetry, string DeviceType, Activity? Span, ILogger? Logger, Activity? Current);

/// <summary>An observer that counts the repeats it was told about and throws the failure a test gave it on every one of them.</summary>
/// <param name="failure">The exception that every repeat throws.</param>
/// <param name="beforeThrow">What the observer does before it throws, for example cancel the token of the call; <see langword="null"/> for nothing.</param>
internal sealed class ThrowingConnectRetryObserver(Exception failure, Action? beforeThrow = null) : IConnectRetryObserver
{
	/// <summary>Gets how many repeats the observer was told about, whether or not it threw.</summary>
	public int Calls { get; private set; }

	/// <inheritdoc/>
	public void Retrying(ConnectRetry retry)
	{
		Calls++;
		beforeThrow?.Invoke();
		throw failure;
	}
}

/// <summary>An observer that keeps every repeat it was told about, in order.</summary>
internal sealed class RecordingConnectRetryObserver : IConnectRetryObserver
{
	private readonly List<ConnectRetry> _retries = [];

	/// <summary>Gets the repeats, in the order the client reported them.</summary>
	public IReadOnlyList<ConnectRetry> Retries => _retries;

	/// <inheritdoc/>
	public void Retrying(ConnectRetry retry) => _retries.Add(retry);
}
