// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The transport factory that puts a <see cref="FaultInjectingTransport"/> in front of every transport that the factory of the session protocol opens, and the part of the fault-injection verb that applies it to a credential domain.
/// </summary>
/// <remarks>
/// <para>
/// <b>A decorator, not a protocol.</b> The factory is named by the factory it wraps, so the transport factory that the session protocol of the domain registered is still found by the key of its protocol, and it registers nothing: the descriptor of the protocol, its default port
/// and its secrets contributors are the ones the protocol registered, and the request goes to the wrapped factory as it came.
/// </para>
/// <para>
/// <b>How it is applied.</b> The way the recording decorator is applied (see <see cref="RecordingTransport"/>): <see cref="Apply"/> leaves the registrations of the protocol alone and replaces the registration of the session factory of the domain, which must be a factory
/// registration (the built-in one is), by one that runs the original factory against a view of the container whose transport factories are the registered ones, each wrapped. The wrapping is done when the session factory is created, so the protocol can be selected before or after the
/// verb. A registration that was replaced by an earlier decorator is a factory registration too, so decorators stack: the one that was added first is wrapped around the ones that were added after it, which is the outermost layer.
/// </para>
/// <para>
/// <b>The clock.</b> The delays of the faults run on the manual clock, so the clock that the factory is given with the request (the <see cref="TimeProvider"/> of the container) must be a <see cref="ManualTimeProvider"/>; any other clock is refused at the first connection, with a fixed message.
/// </para>
/// </remarks>
/// <param name="inner">The factory whose transports are disturbed.</param>
/// <param name="faults">The faults to put into every connection.</param>
internal sealed class FaultInjectingTransportFactory(IDeviceTransportFactory inner, FaultPlan faults) : IDeviceTransportFactory
{
	/// <summary>The message of the refusal of a connection whose clock is not a manual clock.</summary>
	internal const string NO_MANUAL_CLOCK = "The fault injection needs a ManualTimeProvider as the TimeProvider of the container: the delays of the faults run on the manual clock and never sleep.";

	/// <summary>The text of the problem that is recorded when the session factory of the domain cannot be wrapped.</summary>
	internal const string CANNOT_APPLY = "The fault injection cannot be put in front of the transport: the session factory of the credential domain is not registered by a factory delegate, which is the only registration that can be given wrapped transport factories.";

	/// <inheritdoc/>
	public string Name => inner.Name;

	/// <summary>Puts the faults in front of the transports of a credential domain.</summary>
	/// <param name="builder">The decorators scope of the domain.</param>
	/// <param name="faults">The faults to put into every connection.</param>
	/// <remarks>
	/// Replaces the registration of <see cref="IDeviceSessionFactory"/> of the domain, in place, when it is a factory registration, which the built-in one is. Any other registration (a type or an instance that the host selected) cannot be given wrapped transport factories: the verb
	/// then records a problem on the transport-decorator seam, which fails the start of the host, instead of doing nothing.
	/// </remarks>
	internal static void Apply(IDecoratorsBuilder builder, FaultPlan faults)
	{
		IServiceCollection services = builder.Services;
		for (int index = services.Count - 1; index >= 0; index--)
		{
			ServiceDescriptor descriptor = services[index];
			if (descriptor.ServiceType != typeof(IDeviceSessionFactory) || !Equals(descriptor.ServiceKey, builder.Name))
			{
				continue;
			}

			if (WrapFactoriesOf(descriptor, builder.Name, faults) is { } replacement)
			{
				services[index] = replacement;
				return;
			}

			break;
		}

		_ = builder.RecordFinding(FeatureSeams.TRANSPORT_DECORATOR, TransportDecoratorBuilderExtensions.FAULT_INJECTION_KEY, FeatureSeverity.Problem, CANNOT_APPLY, TestProtocolBuilderExtensions.OWNER);
	}

	/// <inheritdoc/>
	/// <exception cref="DeviceUnsupportedException">The clock of the request is not a <see cref="ManualTimeProvider"/>; nothing was opened and the message is fixed (<see cref="NO_MANUAL_CLOCK"/>).</exception>
	public async ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (request.TimeProvider is not ManualTimeProvider clock)
		{
			throw new DeviceUnsupportedException(NO_MANUAL_CLOCK);
		}

		IDeviceTransport transport = await inner.CreateAsync(request, cancellationToken).ConfigureAwait(false);
		return new FaultInjectingTransport(transport, faults, clock);
	}

	private static ServiceDescriptor? WrapFactoriesOf(ServiceDescriptor descriptor, string? domain, FaultPlan faults)
	{
		if (descriptor.IsKeyedService)
		{
			return descriptor.KeyedImplementationFactory is { } createKeyed
				? ServiceDescriptor.DescribeKeyed(typeof(IDeviceSessionFactory), domain, (provider, key) => CreateThrough(view => createKeyed(view, key), provider, domain, faults), descriptor.Lifetime)
				: null;
		}

		return descriptor.ImplementationFactory is { } create
			? ServiceDescriptor.Describe(typeof(IDeviceSessionFactory), provider => CreateThrough(create, provider, domain, faults), descriptor.Lifetime)
			: null;
	}

	// Runs the registration that was replaced against the view and fails when it never took its transport factories from it (a keyed domain that shares the session factory of the default domain, or a host factory that builds its own transports):
	// faults that are not applied must not pass for faults that were.
	private static object CreateThrough(Func<IServiceProvider, object> create, IServiceProvider provider, string? domain, FaultPlan faults)
	{
		FaultView view = new(provider, domain, faults);
		object sessionFactory = create(view);
		return view.Served ? sessionFactory : throw new InvalidOperationException(NotApplied(domain));
	}

	private static string NotApplied(string? domain) =>
		"The fault injection cannot be applied to " + (domain is null ? "the default credential domain" : "the credential domain '" + domain + "'") + ": its session factory did not take its transport factories from the container.";

	// The container as the built-in session factory of the domain sees it: every other service is the container's own, and the transport factories of the domain come back wrapped.
	private sealed class FaultView(IServiceProvider inner, string? domain, FaultPlan faults) : IServiceProvider, IKeyedServiceProvider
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
			return [.. ((IEnumerable<IDeviceTransportFactory>)factories!).Select(factory => new FaultInjectingTransportFactory(factory, faults))];
		}
	}
}
