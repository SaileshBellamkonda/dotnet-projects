// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Integration.AotSmoke;

/// <summary>
/// The composition root of the smoke host: the way an application wires NetTiller (a service collection, the protocol verbs, options from configuration, the seams), the two scripted devices the
/// steps talk to, and the in-process listeners of the telemetry.
/// </summary>
/// <remarks>
/// <para>
/// Four credential domains are registered. The default domain reads its credentials from the configuration, records a session transcript for every session and takes no pool. The
/// domain <c>lab</c> takes its credentials from a credential provider, pools its sessions and retries a failed connect. The domain <c>slot</c> is the one the leases are opened in: it
/// has one slot per device, a short wait for it and a pool, and it selects Telnet and then calls a verb of the host that adds the facilities, the state sources and a preference between them. Each domain talks to a
/// scripted device of its own, so that the lease or the pooled idle session of one domain never holds the single slot of the device of another. The lease store belongs to the whole container, so the default domain
/// selects the in-memory store once for all four.
/// </para>
/// <para>
/// A credential domain has one session protocol. The default domain and the domain <c>lab</c> select Telnet (the scripted devices speak it); the domain <c>ssh</c> selects SSH and holds the
/// SSH options that the options step reads and a CLI output parser that declares types for some columns (the structured step reads its chain), and no device of the steps connects through it.
/// </para>
/// </remarks>
internal sealed class SmokeHost : IAsyncDisposable
{
	/// <summary>The service key of the second credential domain.</summary>
	internal const string LAB_KEY = "lab";

	/// <summary>The service key of the third credential domain.</summary>
	internal const string SLOT_KEY = "slot";

	/// <summary>The service key of the credential domain that speaks SSH.</summary>
	internal const string SSH_KEY = "ssh";

	/// <summary>The service key of the credential domain that speaks RESTCONF.</summary>
	internal const string RESTCONF_KEY = "restconf";

	private readonly string _root;

	private readonly ActivityListener _activities;

	private readonly MeterListener _meters = new();

	private readonly ConcurrentQueue<string> _spans = new();

	private readonly ConcurrentDictionary<string, long> _measurements = new(StringComparer.Ordinal);

	private SmokeHost(string root, ScriptedTelnetDevice defaultDevice, ScriptedTelnetDevice labDevice, ScriptedTelnetDevice slotDevice, ScriptedRestConfDevice restConfDevice, ServiceProvider provider)
	{
		_root = root;
		RestConfDevice = restConfDevice;
		DefaultDevice = defaultDevice;
		LabDevice = labDevice;
		SlotDevice = slotDevice;
		Provider = provider;

		_activities = new ActivityListener
		{
			ShouldListenTo = static source => string.Equals(source.Name, NetTillerTelemetryNames.ACTIVITY_SOURCE_NAME, StringComparison.Ordinal),
			Sample = static (ref _) => ActivitySamplingResult.AllDataAndRecorded,
			ActivityStopped = activity => _spans.Enqueue(activity.OperationName),
		};
		ActivitySource.AddActivityListener(_activities);

		_meters.InstrumentPublished = static (instrument, listener) =>
		{
			if (string.Equals(instrument.Meter.Name, NetTillerTelemetryNames.METER_NAME, StringComparison.Ordinal))
			{
				listener.EnableMeasurementEvents(instrument);
			}
		};
		_meters.SetMeasurementEventCallback<long>((instrument, measurement, _, _) => _ = _measurements.AddOrUpdate(instrument.Name, measurement, (_, total) => total + measurement));
		_meters.SetMeasurementEventCallback<double>((instrument, _, _, _) => _ = _measurements.AddOrUpdate(instrument.Name, 1, static (_, total) => total + 1));
		_meters.Start();
	}

	/// <summary>Gets the scripted device of the default domain.</summary>
	internal ScriptedTelnetDevice DefaultDevice { get; }

	/// <summary>Gets the scripted device of the domain <c>lab</c>.</summary>
	internal ScriptedTelnetDevice LabDevice { get; }

	/// <summary>Gets the scripted device of the domain <c>slot</c>.</summary>
	internal ScriptedTelnetDevice SlotDevice { get; }

	/// <summary>Gets the in-memory RESTCONF device of the domain <c>restconf</c>.</summary>
	internal ScriptedRestConfDevice RestConfDevice { get; }

	/// <summary>Gets the service provider of the application.</summary>
	internal ServiceProvider Provider { get; }

	/// <summary>Gets the catalog of the features the verbs of the application recorded: what is in force, by seam, key, scope, domain and owner, and the findings the recording made.</summary>
	internal FeatureCatalog Features => Provider.GetRequiredService<FeatureCatalog>();

	/// <summary>Gets the directory the session transcripts of the default domain are written to.</summary>
	internal string TranscriptDirectory => Path.Combine(_root, "transcripts");

	/// <summary>Gets the names of the activities that stopped, in the order they did.</summary>
	internal IReadOnlyList<string> Spans => [.. _spans];

	/// <summary>Gets the sum of the long measurements, and the count of the others, by instrument name.</summary>
	internal IReadOnlyDictionary<string, long> Measurements => _measurements;

	/// <summary>Builds the application: the scripted devices first, then the container that wires NetTiller to them.</summary>
	/// <param name="root">A directory the host may write to; it holds the transcripts.</param>
	/// <returns>The host.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The devices and the provider are owned by the returned host, which disposes them.")]
	internal static SmokeHost Create(string root)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(root);

		ScriptedTelnetDevice defaultDevice = new(requiresLogin: true);
		ScriptedTelnetDevice labDevice = new(requiresLogin: true);
		ScriptedTelnetDevice slotDevice = new(requiresLogin: true);
		ScriptedRestConfDevice restConfDevice = new();

		Dictionary<string, string?> settings = new(StringComparer.Ordinal)
		{
			["NetTiller:Username"] = "admin",
			["NetTiller:Password"] = ScriptedTelnetDevice.ACCOUNT_PASSWORD,
			["NetTiller:ConnectionTimeout"] = "00:00:20",
			["NetTiller:ReadTimeout"] = "00:00:15",
			["NetTiller:ConfigReadTimeout"] = "00:00:20",
			["NetTiller:SessionAcquireTimeout"] = "00:00:15",
			["NetTiller:SessionCloseTimeout"] = "00:00:03",
			["NetTiller:SessionLogDirectory"] = Path.Combine(root, "transcripts"),
			["NetTiller:SecretLinePatterns:0"] = @"^\s*ntp server\b.*$",

			["NetTiller:Lab:ConnectionTimeout"] = "00:00:20",
			["NetTiller:Lab:ReadTimeout"] = "00:00:15",
			["NetTiller:Lab:SessionAcquireTimeout"] = "00:00:15",
			["NetTiller:Lab:SessionCloseTimeout"] = "00:00:03",
			["NetTiller:Lab:SessionPoolEnabled"] = "true",
			["NetTiller:Lab:SessionPoolMaxIdleSessions"] = "2",
			// Longer than the whole run (the deadline is 4 minutes): the idle session of this domain is never reaped by the clock, so the eviction counters that the steps print are the
			// ones the steps cause.
			["NetTiller:Lab:SessionPoolIdleTimeout"] = "00:05:00",
			["NetTiller:Lab:ConnectRetry:MaxAttempts"] = "2",
			["NetTiller:Lab:ConnectRetry:InitialDelay"] = "00:00:00.050",
			["NetTiller:Lab:ConnectRetry:MaxDelay"] = "00:00:00.200",

			["NetTiller:Slot:Username"] = "slot-user",
			["NetTiller:Slot:Password"] = ScriptedTelnetDevice.ACCOUNT_PASSWORD,
			["NetTiller:Slot:ConnectionTimeout"] = "00:00:20",
			["NetTiller:Slot:ReadTimeout"] = "00:00:15",
			["NetTiller:Slot:SessionAcquireTimeout"] = "00:00:00.300",
			["NetTiller:Slot:SessionCloseTimeout"] = "00:00:03",
			["NetTiller:Slot:MaxConcurrentSessionsPerDevice"] = "1",
			["NetTiller:Slot:SessionPoolEnabled"] = "true",
			["NetTiller:Slot:SessionPoolMaxIdleSessions"] = "1",
			["NetTiller:Slot:SessionPoolIdleTimeout"] = "00:05:00",

			["NetTiller:RestConf:Username"] = "restconf-user",
			["NetTiller:RestConf:Password"] = ScriptedRestConfDevice.ACCOUNT_PASSWORD,
			["NetTiller:RestConf:DeviceType"] = "generic",
			["NetTiller:RestConf:ConnectionTimeout"] = "00:00:20",
			["NetTiller:RestConf:SessionAcquireTimeout"] = "00:00:15",

			["Telnet:Allow"] = "true",

			["Ssh:HostKeyVerification"] = "Strict",
			["Ssh:KeepAliveInterval"] = "00:00:05",
			["Ssh:MaxConcurrentChannels"] = "2",
			["Ssh:AllowKeyboardInteractive"] = "false",

			["RestConf:RootPath"] = "/restconf",
			["RestConf:AuthenticationMode"] = "Basic",
			["RestConf:RequestTimeout"] = "00:00:20",
		};

		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
		string auditPath = Path.Combine(root, "audit.chain");

		ServiceCollection services = new();
		_ = services.AddSingleton(configuration);
		_ = services.AddSingleton(typeof(ILogger<>), typeof(SmokeLogger<>));

		_ = services
			.AddNetTiller("NetTiller", validateOptionsOnStart: true)
			.ConfigureDrivers(static drivers => drivers.AddDefaultDrivers().AddDangerousCommandLists())
			.UseTelnetProtocol("Telnet")
			.UseInMemoryLeaseStore()
			.ConfigureObservability(static observability => observability.AddHealthChecks())
			.ConfigureGovernance(governance => governance
				.AddOperationFilter<CountingFilter>()
				.AddPolicyEngine()
				.AddHashChainedAudit(() => new FileStream(auditPath, FileMode.Create, FileAccess.Write, FileShare.Read))
				.AddCallbackApproval(static (context, _) => ValueTask.FromResult<ApprovalDecision?>(ApprovalDecision.Approve(context.ApprovalReasonCodes))))
			.UseOutputParser<LineCountCliParser>()
			.AddStructuredOutputParser<ShowVersionParser>();

		// A credential domain has one session protocol, so the SSH options of the host live in a domain of their own, which no device of the steps uses.
		_ = services
			.AddNetTiller(configure: null, serviceKey: SSH_KEY)
			.UseSshProtocol("Ssh")
			.UseOutputParser<TypedTableCliParser>();

		// The connect retry is the policy of a package: the lab domain selects it, its options are bound from the section of the domain through the source-generated binder, as the options of NetTiller are, and the
		// validation at start covers them like the options of the domain.
		_ = services.AddOptions<ConnectRetryOptions>(LAB_KEY).BindConfiguration("NetTiller:Lab:ConnectRetry");
		_ = services
			.AddNetTiller("NetTiller:Lab", LAB_KEY, validateOptionsOnStart: true)
			.UseTelnetProtocol("Telnet")
			.UseConnectRetryPolicy(validateOptionsOnStart: true)
			.ConfigureObservability(static observability => observability.AddHealthChecks())
			.UseCredentialProvider<LabCredentialProvider>();

		// The third domain selects Telnet, the protocol of its scripted device, and then calls a verb of the host, the way an application calls the verbs of a package it brings itself.
		_ = services
			.AddNetTiller("NetTiller:Slot", SLOT_KEY, validateOptionsOnStart: true)
			.UseTelnetProtocol(static options => options.Allow = true)
			.AddSmokeFacilities();

		// The fourth domain speaks RESTCONF over an exchange whose handler is the in-memory device, so that the run opens no socket and needs no certificate. The factory is the seam that the package gives its tests.
		_ = services.AddSingleton<RestConfExchangeFactory>((restConfOptions, time, authentication) => new RestConfHttpExchange(restConfDevice, restConfOptions, time, authentication));
		_ = services
			.AddNetTiller("NetTiller:RestConf", RESTCONF_KEY, validateOptionsOnStart: true)
			.UseRestConfProtocol("RestConf", validateOptionsOnStart: true);

		return new SmokeHost(root, defaultDevice, labDevice, slotDevice, restConfDevice, services.BuildServiceProvider());
	}

	/// <summary>Gets the client of the default domain.</summary>
	/// <returns>The client.</returns>
	internal INetTillerClient DefaultClient() => Provider.GetRequiredService<INetTillerClient>();

	/// <summary>Gets the client of the domain <c>lab</c>.</summary>
	/// <returns>The client.</returns>
	internal INetTillerClient LabClient() => Provider.GetRequiredKeyedService<INetTillerClient>(LAB_KEY);

	/// <summary>Gets the client of the domain <c>slot</c>, as the contract that opens a session lease.</summary>
	/// <returns>The device client.</returns>
	internal INetTillerDeviceClient SlotDeviceClient() => Provider.GetRequiredKeyedService<INetTillerDeviceClient>(SLOT_KEY);

	/// <summary>Gets the RESTCONF client of the domain <c>restconf</c>.</summary>
	/// <returns>The client.</returns>
	internal IRestConfClient RestConfClient() => Provider.GetRequiredKeyedService<IRestConfClient>(RESTCONF_KEY);

	/// <summary>Gets the client of the domain <c>slot</c>, as the contract that runs single operations.</summary>
	/// <returns>The client.</returns>
	internal INetTillerClient SlotClient() => Provider.GetRequiredKeyedService<INetTillerClient>(SLOT_KEY);

	/// <summary>Disposes the application (which closes its clients and their pooled sessions) and then the devices.</summary>
	/// <returns>A task that completes when everything is disposed.</returns>
	internal async ValueTask DisposeProviderAsync() => await Provider.DisposeAsync();

	/// <inheritdoc />
	public async ValueTask DisposeAsync()
	{
		await Provider.DisposeAsync();
		_activities.Dispose();
		_meters.Dispose();
		DefaultDevice.Dispose();
		LabDevice.Dispose();
		SlotDevice.Dispose();
		RestConfDevice.Dispose();
	}
}
