// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Features;
using GoldBull.Ssh.Protocol.Transport;
using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Defence;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Handlers;
using GoldBull.Ssh.Server.Separation;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// What a server runs with, taken from the container once for each start. Host keys of a provider are asked for again
/// with each connection, so that they can change.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed record SshServerSettings
{
	private const string PUBLIC_KEY = "publickey";
	private const string PASSWORD = "password";
	private const string INTERACTIVE = "keyboard-interactive";
	private const string HOST_BASED = "hostbased";

	private SshServerSettings()
	{
	}

	/// <summary>Gets the methods the library brings, in the order a client is told of them.</summary>
	public static IReadOnlyList<string> BuiltInMethods => [PUBLIC_KEY, PASSWORD, INTERACTIVE, HOST_BASED];

	public required ISshRegistry Registry { get; init; }

	public required SshLimits Limits { get; init; }

	public required TimeProvider TimeProvider { get; init; }

	public required ILogger Logger { get; init; }

	/// <summary>Gets what records the sessions, or <see langword="null"/> when nothing does.</summary>
	public ISshSessionRecorder? Recorder { get; init; }

	/// <summary>Gets what redacts the classified values of a log record.</summary>
	public required IRedactorProvider Redactors { get; init; }

	/// <summary>Gets what takes the audit events, or <see langword="null"/> when nothing does.</summary>
	public ISshAuditRecorder? Audit { get; init; }

	public required IReadOnlyList<ISshSigner> HostKeys { get; init; }

	public required IReadOnlyList<ISshHostKeyProvider> HostKeyProviders { get; init; }

	public required ISshServerListenerFactory Listener { get; init; }

	/// <summary>Gets the layers over what the listener accepts, the outermost first.</summary>
	public required IReadOnlyList<ISshCarrierLayer> CarrierLayers { get; init; }

	/// <summary>
	/// Gets how many layers have to be up before the address is the client's: those up to the last one that replaces it,
	/// none where no layer does.
	/// </summary>
	public required int LayersBeforeTheClientIsKnown { get; init; }

	/// <summary>Gets whether a layer gives the client another address than the one that connected.</summary>
	public bool LayersNameTheClient => LayersBeforeTheClientIsKnown > 0;

	public required SshServerAuthentication Authentication { get; init; }

	/// <summary>Gets what makes the authority of each connection.</summary>
	public required ISshServerAuthorityFactory Authorities { get; init; }

	public required SshServerAuthorization Authorization { get; init; }

	/// <summary>Gets what approves held requests; without one they are denied.</summary>
	public ISshApprover? Approver { get; init; }

	/// <summary>Gets how long a held request waits for its approval.</summary>
	public required TimeSpan ApprovalTimeout { get; init; }

	/// <summary>Gets the approvals of one connection, recorded with <paramref name="audit"/>.</summary>
	public SshServerApprovals ApprovalsFor(ISshAuditRecorder? audit) => new(Approver, ApprovalTimeout, TimeProvider, audit, Redaction, Logger);

	/// <summary>Gets what gives the command lines that may be stored.</summary>
	public required SshCommandRedaction Redaction { get; init; }

	public required SshServerDefenceOptions Defence { get; init; }

	/// <summary>Gets what counts the failed attempts.</summary>
	public required ISshAttemptGuard Guard { get; init; }

	/// <summary>Gets the built-in guard of attempts, or <see langword="null"/> where another one is selected.</summary>
	public SshAttemptGuard? BuiltInGuard { get; init; }

	public required SshAddressLists Addresses { get; init; }

	public required SshServerAdmission Admission { get; init; }

	public ISshCommandHandler? Commands { get; init; }

	public ISshShellHandler? Shell { get; init; }

	/// <summary>Gets whether a session can be asked for a command, which a network process is told and does not run.</summary>
	public bool RunsCommands { get; init; }

	/// <summary>Gets whether a session can be asked for a shell.</summary>
	public bool RunsShell { get; init; }

	/// <summary>Gets the banner a client is sent before authentication; empty for none.</summary>
	public string Banner { get; init; } = "";

	/// <summary>
	/// Gets the composed middleware, or <see langword="null"/> when none runs here, as in a network process.
	/// </summary>
	public SshServerMiddlewarePipelines? Middleware { get; init; }

	/// <summary>Gets how long a middleware has before its request is refused.</summary>
	public TimeSpan MiddlewareTimeLimit { get; init; }

	/// <summary>Gets the names of the registered middleware.</summary>
	public IReadOnlyList<string> MiddlewareNames { get; init; } = [];

	/// <summary>Gets the name of the server, or <see langword="null"/> for the unnamed one.</summary>
	public string? ServerName { get; init; }

	/// <summary>Gets the names a network process has to serve; empty where the server is not separated.</summary>
	public IReadOnlyList<string> Manifest { get; init; } = [];

	public required IReadOnlyList<ISshChannelHandler> ChannelHandlers { get; init; }

	public required IReadOnlyList<ISshChannelRequestHandler> ChannelRequestHandlers { get; init; }

	public required IReadOnlyList<ISshGlobalRequestHandler> GlobalRequestHandlers { get; init; }

	public required IReadOnlyList<ISshSubsystem> Subsystems { get; init; }

	/// <summary>Gets the extensions the server tells its clients of.</summary>
	public required IReadOnlyList<ISshExtension> Extensions { get; init; }

	/// <summary>Gets the filters of the text of a client that is logged.</summary>
	/// <value>In the order of their registration.</value>
	public required IReadOnlyList<ISshPeerTextFilter> PeerTextFilters { get; init; }

	/// <summary>Gets the hooks that take part in the connections.</summary>
	public required SshServerHooks Hooks { get; init; }

	/// <summary>Gets the path policies, which a subsystem that serves files asks.</summary>
	public required IReadOnlyList<ISshPathPolicy> PathPolicies { get; init; }

	/// <summary>Gets the forwarding protocols that have a connector, with it.</summary>
	public required IReadOnlyList<(ISshForwardingProtocol Protocol, ISshForwardingConnector Connector)> Forwardings { get; init; }

	public required IReadOnlyList<ISshForwardingPolicy> ForwardingPolicies { get; init; }

	/// <summary>Gets what resolves the host names of forwarding requests.</summary>
	public required ISshNameResolver NameResolver { get; init; }

	/// <summary>Gets whether any policy could allow a forwarding.</summary>
	public bool MayAllowForwarding => ForwardingPolicies.Any(static policy => policy is not ISshForwardingRestriction);

	/// <summary>Gets the forwarding protocols the server can listen for, each with what makes its listeners.</summary>
	public required IReadOnlyList<(ISshForwardingProtocol Protocol, ISshForwardingListenerFactory Factory)> ForwardingListeners { get; init; }

	public required IReadOnlyList<ISshSessionEnvironmentSource> EnvironmentSources { get; init; }

	public required SshServerSessionOptions SessionOptions { get; init; }

	/// <summary>Gets whether the server has operating system accounts, whose programs run only as the account.</summary>
	public bool RunsAsAccount { get; init; }

	/// <summary>Gets what serves the files of operating system accounts, or <see langword="null"/> when nothing does.</summary>
	public IReadOnlyList<ISshAccountService> AccountServices { get; init; } = [];

	/// <summary>Gets what keeps the sessions that can be resumed, or <see langword="null"/> when nothing does.</summary>
	public ISshServerResumeStore? ResumeStore { get; init; }

	/// <summary>Gets the session requests that make an endpoint for the programs of an account.</summary>
	public required IReadOnlyList<ISshAccountForwarding> AccountForwardings { get; init; }

	/// <summary>Gets how the server is separated, or <see langword="null"/> when everything runs in its process.</summary>
	public SshServerSeparationOptions? Separation { get; init; }

	/// <summary>Gets a value that indicates whether a separated server serves carriers that are not sockets.</summary>
	public bool PumpsInProcessCarriers { get; init; }

	public static SshServerSettings Resolve(IServiceProvider provider, string? name, SshAttemptGuard? kept = null)
	{
		string optionsName = name ?? Options.DefaultName;
		SshServerSetup setup = provider.GetRequiredService<SshServerSetup>();
		ISshRegistry registry = name is null ? provider.GetRequiredService<ISshRegistry>() : provider.GetRequiredKeyedService<ISshRegistry>(name);
		SshLimits limits = provider.GetRequiredService<IOptionsMonitor<SshLimits>>().Get(optionsName);
		TimeProvider time = provider.GetService<TimeProvider>() ?? TimeProvider.System;
		ILogger logger = provider.GetService<ILoggerFactory>()?.CreateLogger("GoldBull.Ssh.Server") ?? NullLogger.Instance;
		SshServerAuthorization authorization = new(
			[.. setup.Items<ISshAuthorizationPolicy>(provider, name, SshServerFeatureSeams.AUTHORIZATION_POLICY).Select(static item => item.Item)],
			logger);
		SshServerListenOptions listen = provider.GetRequiredService<IOptionsMonitor<SshServerListenOptions>>().Get(optionsName);
		SshServerSeparationOptions separation = provider.GetRequiredService<IOptionsMonitor<SshServerSeparationOptions>>().Get(optionsName);
		SshServerDefenceOptions defence = provider.GetRequiredService<IOptionsMonitor<SshServerDefenceOptions>>().Get(optionsName);

		// One for the attempts and for the connections, so that a locked source is refused at the accept.
		ISshAttemptGuard? selected = setup.Selected<ISshAttemptGuard>(provider, name, SshServerFeatureSeams.ATTEMPT_GUARD);

		// The one of the configuration before keeps its count, so that a reload lets no locked out source back in.
		SshAttemptGuard? builtIn = selected is null ? kept ?? new SshAttemptGuard(defence, time) : null;
		ISshAttemptGuard guard = selected ?? builtIn!;

		IReadOnlyList<ISshCarrierLayer> layers = [.. Registered<ISshCarrierLayer>(provider, name)];
		ISshApprover? approver = setup.Selected<ISshApprover>(provider, name, SshServerPolicyFeatureSeams.APPROVER);
		SshServerOptions options = provider.GetRequiredService<IOptionsMonitor<SshServerOptions>>().Get(optionsName);

		SshCommandRedaction redaction = new(setup.Selected<ISshCommandRedactor>(provider, name, SshServerPolicyFeatureSeams.COMMAND_REDACTOR), logger);
		ISshPublicKeyVerifier? keys = PublicKeys(provider, setup, name, time);

		ISshCommandHandler? commands = setup.Selected<ISshCommandHandler>(provider, name, SshServerHandlerFeatureSeams.COMMAND_HANDLER);
		ISshShellHandler? shell = setup.Selected<ISshShellHandler>(provider, name, SshServerHandlerFeatureSeams.SHELL_HANDLER);

		return new SshServerSettings
		{
			Banner = options.Banner ?? "",
			RunsCommands = commands is not null,
			RunsShell = shell is not null,
			PumpsInProcessCarriers = options.PumpInProcessCarriers,
			ServerName = name,
			Middleware = provider.GetService<SshServerMiddlewarePipelines>(),
			MiddlewareTimeLimit = options.MiddlewareTimeLimit,
			MiddlewareNames = [.. setup.Factories<ISshServerMiddleware>(provider, name, SshFeatureSeams.SERVER_MIDDLEWARE).Select(static item => item.Key)],
			Manifest = separation.Enabled ? SshServerManifest.Of(provider, name) : [],
			Redaction = redaction,
			Separation = separation.Enabled ? separation : null,
			RunsAsAccount = Registered<ISshAccountProvider>(provider, name).Any(),
			AccountServices = [.. provider.GetKeyedServices<ISshAccountService>(name)],
			ResumeStore = name is null ? provider.GetService<ISshServerResumeStore>() : provider.GetKeyedService<ISshServerResumeStore>(name),
			AccountForwardings = [.. Serving<ISshAccountForwarding>(provider, name)],
			Registry = registry,
			Limits = limits,
			TimeProvider = time,
			Authorities = provider.GetService<ISshServerAuthorityFactory>() ?? new SshInProcessAuthorityFactory(),
			Logger = logger,
			Redactors = provider.GetService<IRedactorProvider>() ?? RedactorProvider.Default,
			Audit = provider.GetSshAuditRecorder(name),
			Recorder = Serving<ISshSessionRecorder>(provider, name).LastOrDefault(),
			HostKeys = [.. setup.Items<ISshSigner>(provider, name, SshServerHandlerFeatureSeams.HOST_KEY).Select(static item => item.Item)],
			HostKeyProviders = [.. setup.Items<ISshHostKeyProvider>(provider, name, SshServerHandlerFeatureSeams.HOST_KEY).Select(static item => item.Item)],
			Listener = setup.Selected<ISshServerListenerFactory>(provider, name, SshServerHandlerFeatureSeams.LISTENER)
				?? new SshTcpServerListenerFactory(listen),
			CarrierLayers = layers,
			LayersBeforeTheClientIsKnown = KnownAfter(layers),
			Authentication = new SshServerAuthentication(new SshServerAuthenticationSettings
			{
				Methods = Methods(provider, setup, name, registry, keys, time, logger),
				Accounts = Registered<ISshAccountProvider>(provider, name).LastOrDefault(),
				AccountPolicy = Registered<ISshAccountPolicy>(provider, name).LastOrDefault(),
				PublicKeys = keys,
				Policy = setup.Selected<ISshAuthenticationPolicy>(provider, name, SshServerFeatureSeams.AUTHENTICATION_POLICY),
				Guard = guard,
				KeyUses = setup.Selected<ISshKeyUseRecorder>(provider, name, SshServerPolicyFeatureSeams.KEY_USE_RECORDER),
				AuthorizeLogin = (user, audit, cancellationToken) => authorization.AllowsLoginAsync(
					user,
					new SshServerApprovals(approver, options.ApprovalTimeout, time, audit, redaction, logger),
					cancellationToken),
				IsAdministrator = userName => SshAdministratorAccounts.IsAdministrator(userName, logger),
				Limits = limits,
				Options = options,
				TimeProvider = time,
				Logger = logger,
			}),
			Authorization = authorization,
			Approver = approver,
			ApprovalTimeout = options.ApprovalTimeout,
			Defence = defence,
			Guard = guard,
			BuiltInGuard = builtIn,
			Addresses = new SshAddressLists(defence),
			Admission = new SshServerAdmission(
				[.. setup.Items<ISshAddressPolicy>(provider, name, SshServerFeatureSeams.ADDRESS_POLICY).Select(static item => item.Item)],
				guard,
				limits.HandshakeTimeout,
				time,
				logger),
			Commands = commands,
			Shell = shell,
			ChannelHandlers = [.. Serving<ISshChannelHandler>(provider, name)],
			ChannelRequestHandlers = [.. Serving<ISshChannelRequestHandler>(provider, name)],
			GlobalRequestHandlers = [.. Serving<ISshGlobalRequestHandler>(provider, name)],
			Subsystems = [.. Serving<ISshSubsystem>(provider, name)],
			Extensions = [.. Serving<ISshExtension>(provider, name)],
			PeerTextFilters = [.. Serving<ISshPeerTextFilter>(provider, name)],
			Hooks = SshServerHooks.Of(provider, name),
			PathPolicies = [.. setup.Items<ISshPathPolicy>(provider, name, SshServerPolicyFeatureSeams.PATH_POLICY).Select(static item => item.Item)],
			Forwardings = Forwarded(provider, name),
			ForwardingPolicies = [.. Serving<ISshForwardingPolicy>(provider, name)],
			NameResolver = Registered<ISshNameResolver>(provider, name).LastOrDefault() ?? new SshDnsNameResolver(),
			ForwardingListeners = Listened(provider, name),
			// Those of a package that is registered as a service come first: one added with the verb has the last word.
			EnvironmentSources = [.. Serving<ISshSessionEnvironmentSource>(provider, name), .. setup.Items<ISshSessionEnvironmentSource>(provider, name, SshServerHandlerFeatureSeams.SESSION_ENVIRONMENT).Select(static item => item.Item)],
			SessionOptions = provider.GetRequiredService<IOptionsMonitor<SshServerSessionOptions>>().Get(optionsName),
		};
	}

	/// <summary>Gets the signers for one connection.</summary>
	private static int KnownAfter(IReadOnlyList<ISshCarrierLayer> layers)
	{
		for (int count = layers.Count; count > 0; count--)
		{
			if (layers[count - 1].ReplacesRemoteEndPoint)
			{
				return count;
			}
		}

		return 0;
	}

	public async ValueTask<IReadOnlyList<ISshSigner>> GetHostKeysAsync(CancellationToken cancellationToken)
	{
		List<ISshSigner> keys = [.. HostKeys];

		foreach (ISshHostKeyProvider provider in HostKeyProviders)
		{
			keys.AddRange(await provider.GetHostKeysAsync(cancellationToken).ConfigureAwait(false));
		}

		return keys;
	}

	public SshServerTransportOptions TransportOptions(IReadOnlyList<ISshSigner> hostKeys) => new()
	{
		Registry = Registry,
		Limits = Limits,
		TimeProvider = TimeProvider,
		Logger = Logger,
		PeerTextFilters = PeerTextFilters,
		HostKeys = hostKeys,
		Extensions = Extensions,
		KeyExchangeListener = static algorithms => SshServerTelemetry.CountKeyExchange(algorithms.KeyExchange),
	};

	// The handlers and subsystems that serve the clients of a server: never those of a client, one of its name included.
	public static IEnumerable<T> Serving<T>(IServiceProvider provider, string? name)
		where T : class => provider.GetSshHandlers<T>(name, SshBuilderRole.Server);

	// What the channels and authentication verbs of Ssh.Protocol register.
	public static IEnumerable<T> Registered<T>(IServiceProvider provider, string? name)
		where T : class =>
		name is null ? provider.GetServices<T>() : provider.GetKeyedServices<T>(name);

	private static List<(ISshForwardingProtocol, ISshForwardingConnector)> Forwarded(IServiceProvider provider, string? name)
	{
		Dictionary<string, ISshForwardingConnector> connectors = new(StringComparer.Ordinal);

		foreach (ISshForwardingConnector connector in Serving<ISshForwardingConnector>(provider, name))
		{
			connectors[connector.ProtocolName] = connector;
		}

		List<(ISshForwardingProtocol, ISshForwardingConnector)> forwardings = [];

		foreach (ISshForwardingProtocol protocol in Serving<ISshForwardingProtocol>(provider, name))
		{
			if (connectors.TryGetValue(protocol.Name, out ISshForwardingConnector? connector))
			{
				forwardings.Add((protocol, connector));
			}
		}

		return forwardings;
	}

	private static List<(ISshForwardingProtocol, ISshForwardingListenerFactory)> Listened(IServiceProvider provider, string? name)
	{
		Dictionary<string, ISshForwardingListenerFactory> factories = new(StringComparer.Ordinal);

		foreach (ISshForwardingListenerFactory factory in Serving<ISshForwardingListenerFactory>(provider, name))
		{
			factories[factory.ProtocolName] = factory;
		}

		List<(ISshForwardingProtocol, ISshForwardingListenerFactory)> listened = [];

		foreach (ISshForwardingProtocol protocol in Serving<ISshForwardingProtocol>(provider, name))
		{
			if (factories.TryGetValue(protocol.Name, out ISshForwardingListenerFactory? factory))
			{
				listened.Add((protocol, factory));
			}
		}

		return listened;
	}

	// The verifier that was chosen, or the built-in one over the authorized keys store. Without either no key is accepted.
	private static ISshPublicKeyVerifier? PublicKeys(IServiceProvider provider, SshServerSetup setup, string? name, TimeProvider time) =>
		setup.Selected<ISshPublicKeyVerifier>(provider, name, SshServerFeatureSeams.PUBLIC_KEY_VERIFIER)
		?? (Registered<ISshAuthorizedKeyStore>(provider, name).LastOrDefault() is { } store ? new SshAuthorizedKeyVerifier(store, time) : null);

	// A built-in method is offered while it is in force and has something to decide with.
	private static List<ISshServerAuthenticationMethod> Methods(
		IServiceProvider provider,
		SshServerSetup setup,
		string? name,
		ISshRegistry registry,
		ISshPublicKeyVerifier? keys,
		TimeProvider time,
		ILogger logger)
	{
		IReadOnlyList<SshFeatureRecord> effective = provider.GetRequiredService<ISshFeatureCatalog>().Effective;
		List<ISshServerAuthenticationMethod> methods = [];

		bool InForce(string method) => effective.Any(record =>
			record.Seam == SshServerFeatureSeams.AUTHENTICATION_METHOD
			&& record.Key == method
			&& record.BuilderName == name
			&& record.Owner == SshServerVerbs.OWNER);

		ISshPasswordVerifier? passwords = setup.Selected<ISshPasswordVerifier>(provider, name, SshServerFeatureSeams.PASSWORD_VERIFIER);
		ISshInteractiveAuthenticator? interactive =
			setup.Selected<ISshInteractiveAuthenticator>(provider, name, SshServerFeatureSeams.INTERACTIVE_AUTHENTICATOR);
		ISshHostBasedVerifier? hosts = setup.Selected<ISshHostBasedVerifier>(provider, name, SshServerFeatureSeams.HOST_BASED_VERIFIER);

		if (keys is not null && InForce(PUBLIC_KEY))
		{
			methods.Add(new SshServerPublicKeyMethod(registry, keys));
		}

		// The system checks the passwords of its accounts, without a verifier.
		if (passwords is null && Registered<ISshAccountProvider>(provider, name).Any())
		{
			passwords = new SshNoPasswords();
		}

		if (passwords is not null && InForce(PASSWORD))
		{
			methods.Add(new SshServerPasswordMethod(
				passwords,
				setup.Selected<ISshAuthenticationPolicy>(provider, name, SshServerFeatureSeams.AUTHENTICATION_POLICY)));
		}

		if (interactive is not null && InForce(INTERACTIVE))
		{
			TimeSpan delay = provider.GetRequiredService<IOptionsMonitor<SshServerOptions>>().Get(name ?? Options.DefaultName).InteractiveFailureDelay;
			methods.Add(new SshServerInteractiveMethod(interactive, delay, time, logger));
		}

		if (hosts is not null && InForce(HOST_BASED))
		{
			methods.Add(new SshServerHostBasedMethod(registry, hosts));
		}

		methods.AddRange(setup
			.Items<ISshServerAuthenticationMethod>(provider, name, SshServerFeatureSeams.AUTHENTICATION_METHOD)
			.Select(static item => item.Item));

		return methods;
	}
}
