// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The transport factory that puts a <see cref="RecordingTransport"/> in front of every transport that the factory of the session protocol opens, and the part of the recording verb that applies it to a credential domain.
/// </summary>
/// <remarks>
/// <para>
/// <b>A decorator, not a protocol.</b> The factory is named by the factory it wraps, so the transport factory that the session protocol of the domain registered is still found by the key of its protocol, and it registers nothing: the descriptor of the protocol, its default port
/// and its secrets contributors are the ones the protocol registered, and the request goes to the wrapped factory as it came.
/// </para>
/// <para>
/// <b>How it is applied.</b> Selecting a session protocol removes every transport factory of the domain, so a factory registered by the verb would not survive a protocol that is selected after the verb. <see cref="Apply"/> therefore leaves the registrations of the protocol alone and
/// replaces the registration of the session factory of the domain, which must be a factory registration (the built-in one is), by one that runs the original factory against a view of the container whose transport factories are the registered ones, each wrapped. The wrapping is done
/// when the session factory is created and reads the registrations at that time, so the protocol can be selected before or after the verb, or replaced after it.
/// </para>
/// <para>
/// <b>What the wrapper hides.</b> A recorded transport is a <see cref="RecordingTransport"/>, which offers the transport, abort and connection-details interfaces of the wrapped one and nothing else. A capability that a protocol package reaches through an interface of its own transport
/// (the SSH package asks the transport of a session for its connection, which carries the exec and SFTP channels of file transfer and the channel provider) is not offered by the wrapper, so a recorded SSH domain has the interactive conversation and not those capabilities.
/// </para>
/// <para>
/// <b>Where the recording goes.</b> To the <c>recordings</c> folder of <see cref="NetTillerOptions.SessionLogDirectory"/> of the credential domain, written by a <see cref="FileSessionTranscriptSink"/>, one session for each connection that opened. A connection that fails to open
/// leaves no file (the folder is created first, so a destination that cannot be written fails the connection). A domain without the directory refuses the connection with a fixed message before the wrapped factory is asked for anything.
/// </para>
/// <para>
/// <b>Never beside redacted output.</b> A recording receives the text as the device printed it, so a domain with <see cref="NetTillerOptions.RedactCommandOutput"/> on refuses the connection with a fixed message, before the folder is created and before the wrapped factory is asked for anything.
/// The switch is read when the session factory of the domain is made, which is when its client reads it, and again at every connection: either value being on refuses, so a configuration that is reloaded later does not let a recording in beside a client that still redacts.
/// </para>
/// <para>
/// <b>What it masks.</b> The password, the private key and the key passphrase of the request, the password, the enable secret, the private key and the key passphrase of the options of the domain, and the values of the secrets contributors of the domain. The enable secret of a
/// credential that belongs to one target is not on the request and is not visible here.
/// </para>
/// </remarks>
/// <param name="inner">The factory whose transports are recorded.</param>
/// <param name="services">The container that holds the options and the secrets contributors of the credential domain.</param>
/// <param name="domain">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
/// <param name="redactedWhenMade">Whether the domain redacted its command output when this factory was made.</param>
internal sealed class RecordingTransportFactory(IDeviceTransportFactory inner, IServiceProvider services, string? domain, bool redactedWhenMade) : IDeviceTransportFactory
{
	/// <summary>The message of the refusal of a connection of a domain that has no directory to record to.</summary>
	internal const string NO_DIRECTORY = "The recording has no directory to write to: set SessionLogDirectory for the credential domain.";

	/// <summary>The message of the refusal of a connection of a domain that redacts its command output.</summary>
	internal const string OUTPUT_REDACTED =
		"NetTillerOptions.RedactCommandOutput cannot be used together with the recording that AddRecording writes under NetTillerOptions.SessionLogDirectory: a recording receives the device text as the device printed it. Turn one of the two off.";

	/// <summary>The text of the problem that is recorded when the session factory of the domain cannot be wrapped.</summary>
	internal const string CANNOT_APPLY = "The recording cannot be put in front of the transport: the session factory of the credential domain is not registered by a factory delegate, which is the only registration that can be given wrapped transport factories.";

	/// <summary>The folder of the session log directory that receives the recordings.</summary>
	internal const string RECORDINGS_FOLDER = "recordings";

	/// <inheritdoc/>
	public string Name => inner.Name;

	/// <summary>Puts the recording in front of the transports of a credential domain.</summary>
	/// <param name="builder">The decorators scope of the domain.</param>
	/// <remarks>
	/// Replaces the registration of <see cref="IDeviceSessionFactory"/> of the domain, in place, when it is a factory registration, which the built-in one is. Any other registration (a type or an instance that the host selected) cannot be given wrapped transport factories: the verb
	/// then records a problem on the transport-decorator seam, which fails the start of the host, instead of doing nothing.
	/// </remarks>
	internal static void Apply(IDecoratorsBuilder builder)
	{
		IServiceCollection services = builder.Services;
		for (int index = services.Count - 1; index >= 0; index--)
		{
			ServiceDescriptor descriptor = services[index];
			if (descriptor.ServiceType != typeof(IDeviceSessionFactory) || !Equals(descriptor.ServiceKey, builder.Name))
			{
				continue;
			}

			if (WrapFactoriesOf(descriptor, builder.Name) is { } replacement)
			{
				services[index] = replacement;
				return;
			}

			break;
		}

		_ = builder.RecordFinding(FeatureSeams.TRANSPORT_DECORATOR, TransportDecoratorBuilderExtensions.RECORDING_KEY, FeatureSeverity.Problem, CANNOT_APPLY, TestProtocolBuilderExtensions.OWNER);
	}

	/// <inheritdoc/>
	/// <exception cref="DeviceUnsupportedException">The credential domain has no <see cref="NetTillerOptions.SessionLogDirectory"/> (<see cref="NO_DIRECTORY"/>), or it redacts its command output (<see cref="OUTPUT_REDACTED"/>); both messages are fixed.</exception>
	/// <exception cref="IOException">The <c>recordings</c> folder cannot be created; nothing was opened.</exception>
	public async ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		NetTillerOptions options = OptionsOf(services, domain);

		// A client refuses the switch beside the directory when it is made; this connection refuses it too, whenever the directory was set and whatever the switch was changed to since.
		if (redactedWhenMade || options.RedactCommandOutput)
		{
			throw new DeviceUnsupportedException(OUTPUT_REDACTED);
		}

		if (string.IsNullOrWhiteSpace(options.SessionLogDirectory))
		{
			throw new DeviceUnsupportedException(NO_DIRECTORY);
		}

		// The folder is created now: the file sink swallows a write fault and the session would go on with no recording, so a destination that cannot be written fails the connection here, before anything is opened.
		string recordings = Path.Combine(options.SessionLogDirectory, RECORDINGS_FOLDER);
		_ = Directory.CreateDirectory(recordings);

		// The transcript is opened first and creates no file until its first entry, so a connection that fails leaves no file behind.
		SecretMasker masker = new(ConnectionSecrets.Of(request, options, services, domain));
		FileSessionTranscriptSink sink = new(new SessionTranscriptFileOptions { Directory = recordings }, request.TimeProvider, request.Logger);
		ISessionTranscript transcript = await sink
			.OpenAsync(new TranscriptSessionInfo { SessionId = Guid.CreateVersion7(request.TimeProvider.GetUtcNow()), DeviceType = request.DeviceType }, cancellationToken)
			.ConfigureAwait(false);
		IDeviceTransport transport;
		try
		{
			transport = await inner.CreateAsync(request, cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			await transcript.DisposeAsync().ConfigureAwait(false);
			throw;
		}

		return new RecordingTransport(transport, masker, transcript, request.TimeProvider);
	}

	private static NetTillerOptions OptionsOf(IServiceProvider services, string? domain) =>
		domain is null
			? services.GetRequiredService<IOptions<NetTillerOptions>>().Value
			: services.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get(domain);

	// Options that are not valid are not judged here: they fail the connection that reads them.
	private static bool RedactsOutput(IServiceProvider services, string? domain)
	{
		try
		{
			return OptionsOf(services, domain).RedactCommandOutput;
		}
		catch (OptionsValidationException)
		{
			return false;
		}
	}

	private static ServiceDescriptor? WrapFactoriesOf(ServiceDescriptor descriptor, string? domain)
	{
		if (descriptor.IsKeyedService)
		{
			return descriptor.KeyedImplementationFactory is { } createKeyed
				? ServiceDescriptor.DescribeKeyed(typeof(IDeviceSessionFactory), domain, (provider, key) => CreateThrough(view => createKeyed(view, key), provider, domain), descriptor.Lifetime)
				: null;
		}

		return descriptor.ImplementationFactory is { } create
			? ServiceDescriptor.Describe(typeof(IDeviceSessionFactory), provider => CreateThrough(create, provider, domain), descriptor.Lifetime)
			: null;
	}

	// Runs the registration that was replaced against the view and fails when it never took its transport factories from it (a keyed domain that shares the session factory of the default domain, or a host factory that builds its own transports):
	// a recording that is not applied must not pass for one.
	private static object CreateThrough(Func<IServiceProvider, object> create, IServiceProvider provider, string? domain)
	{
		RecordingView view = new(provider, domain);
		object sessionFactory = create(view);
		return view.Served ? sessionFactory : throw new InvalidOperationException(NotApplied(domain));
	}

	private static string NotApplied(string? domain) =>
		"The recording cannot be applied to " + (domain is null ? "the default credential domain" : "the credential domain '" + domain + "'") + ": its session factory did not take its transport factories from the container.";

	// The container as the built-in session factory of the domain sees it: every other service is the container's own, and the transport factories of the domain come back wrapped.
	private sealed class RecordingView(IServiceProvider inner, string? domain) : IServiceProvider, IKeyedServiceProvider
	{
		/// <summary>Gets whether the transport factories of the domain were asked for, and so served wrapped.</summary>
		/// <value><see langword="true"/> once the list of the transport factories of the domain was returned.</value>
		public bool Served { get; private set; }

		/// <inheritdoc/>
		public object? GetService(Type serviceType) =>
			domain is null && IsFactories(serviceType) ? Wrap(inner.GetService(serviceType)) : inner.GetService(serviceType);

		/// <inheritdoc/>
		public object? GetKeyedService(Type serviceType, object? serviceKey) =>
			IsDomain(serviceKey) && IsFactories(serviceType) ? Wrap(Keyed.GetKeyedService(serviceType, serviceKey)) : Keyed.GetKeyedService(serviceType, serviceKey);

		/// <inheritdoc/>
		public object GetRequiredKeyedService(Type serviceType, object? serviceKey) =>
			IsDomain(serviceKey) && IsFactories(serviceType) ? Wrap(Keyed.GetRequiredKeyedService(serviceType, serviceKey)) : Keyed.GetRequiredKeyedService(serviceType, serviceKey);

		private IKeyedServiceProvider Keyed => (IKeyedServiceProvider)inner;

		private static bool IsFactories(Type serviceType) => serviceType == typeof(IEnumerable<IDeviceTransportFactory>);

		private bool IsDomain(object? serviceKey) => domain is not null && serviceKey is string key && string.Equals(key, domain, StringComparison.Ordinal);

		private IDeviceTransportFactory[] Wrap(object? factories)
		{
			Served = true;
			bool redacted = RedactsOutput(inner, domain);
			return [.. ((IEnumerable<IDeviceTransportFactory>)factories!).Select(factory => new RecordingTransportFactory(factory, inner, domain, redacted))];
		}
	}
}
