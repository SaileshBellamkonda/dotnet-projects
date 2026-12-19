// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>Puts a decorator in front of the transport factories that the session factory of a credential domain takes from the container. The transport decorators of this package are written on it.</summary>
/// <remarks>
/// <para>
/// A static class because it keeps nothing: it rewrites one registration of the service collection.
/// </para>
/// </remarks>
internal static class TransportFactoryWrapping
{
	/// <summary>
	/// Replaces the registration of the session factory of the builder's domain with one that runs it against a view of the container, in which the transport factories of the domain come back wrapped. A session factory that is not
	/// registered by a factory delegate cannot be given that view: the call records a problem of the features and changes nothing.
	/// </summary>
	/// <param name="builder">The builder of the decorators of a credential domain.</param>
	/// <param name="key">The feature key of the decorator, under which the problem is recorded.</param>
	/// <param name="subject">What the decorator is called at the start of a message, for example <c>The recording</c>.</param>
	/// <param name="cannotApply">The text of the problem.</param>
	/// <param name="createWrapper">Called once for each list of transport factories that the session factory takes, with the container; returns what wraps one factory of the list.</param>
	internal static void Apply(IDecoratorsBuilder builder, string key, string subject, string cannotApply, Func<IServiceProvider, Func<IDeviceTransportFactory, IDeviceTransportFactory>> createWrapper)
	{
		IServiceCollection services = builder.Services;
		for (int index = services.Count - 1; index >= 0; index--)
		{
			ServiceDescriptor descriptor = services[index];
			if (descriptor.ServiceType != typeof(IDeviceSessionFactory) || !Equals(descriptor.ServiceKey, builder.Name))
			{
				continue;
			}

			if (WrapFactoriesOf(descriptor, builder.Name, subject, createWrapper) is { } replacement)
			{
				services[index] = replacement;
				return;
			}

			break;
		}

		_ = builder.RecordFinding(FeatureSeams.TRANSPORT_DECORATOR, key, FeatureSeverity.Problem, cannotApply, TestProtocolBuilderExtensions.OWNER);
	}

	private static ServiceDescriptor? WrapFactoriesOf(ServiceDescriptor descriptor, string? domain, string subject, Func<IServiceProvider, Func<IDeviceTransportFactory, IDeviceTransportFactory>> createWrapper)
	{
		if (descriptor.IsKeyedService)
		{
			return descriptor.KeyedImplementationFactory is { } createKeyed
				? ServiceDescriptor.DescribeKeyed(typeof(IDeviceSessionFactory), domain, (provider, key) => CreateThrough(view => createKeyed(view, key), provider, domain, subject, createWrapper), descriptor.Lifetime)
				: null;
		}

		return descriptor.ImplementationFactory is { } create
			? ServiceDescriptor.Describe(typeof(IDeviceSessionFactory), provider => CreateThrough(create, provider, domain, subject, createWrapper), descriptor.Lifetime)
			: null;
	}

	// Runs the registration that was replaced against the view and fails when it never took its transport factories from it (a keyed domain that shares the session factory of the default domain, or a host factory that builds its own transports):
	// a decorator that is not applied must not pass for one that is.
	private static object CreateThrough(Func<IServiceProvider, object> create, IServiceProvider provider, string? domain, string subject, Func<IServiceProvider, Func<IDeviceTransportFactory, IDeviceTransportFactory>> createWrapper)
	{
		WrappingView view = new(provider, domain, createWrapper);
		object sessionFactory = create(view);
		return view.Served
			? sessionFactory
			: throw new InvalidOperationException(
				subject + " cannot be applied to " + (domain is null ? "the default credential domain" : "the credential domain '" + domain + "'") + ": its session factory did not take its transport factories from the container.");
	}

	// The container as the built-in session factory of the domain sees it: every other service is the container's own, and the transport factories of the domain come back wrapped.
	private sealed class WrappingView(IServiceProvider inner, string? domain, Func<IServiceProvider, Func<IDeviceTransportFactory, IDeviceTransportFactory>> createWrapper) : IServiceProvider, IKeyedServiceProvider
	{
		public bool Served { get; private set; }

		public object? GetService(Type serviceType) =>
			domain is null && IsFactories(serviceType) ? Wrap(inner.GetService(serviceType)) : inner.GetService(serviceType);

		public object? GetKeyedService(Type serviceType, object? serviceKey) =>
			IsDomain(serviceKey) && IsFactories(serviceType) ? Wrap(Keyed.GetKeyedService(serviceType, serviceKey)) : Keyed.GetKeyedService(serviceType, serviceKey);

		public object GetRequiredKeyedService(Type serviceType, object? serviceKey) =>
			IsDomain(serviceKey) && IsFactories(serviceType) ? Wrap(Keyed.GetRequiredKeyedService(serviceType, serviceKey)) : Keyed.GetRequiredKeyedService(serviceType, serviceKey);

		private IKeyedServiceProvider Keyed => (IKeyedServiceProvider)inner;

		private static bool IsFactories(Type serviceType) => serviceType == typeof(IEnumerable<IDeviceTransportFactory>);

		private bool IsDomain(object? serviceKey) => domain is not null && serviceKey is string key && string.Equals(key, domain, StringComparison.Ordinal);

		private IDeviceTransportFactory[] Wrap(object? factories)
		{
			Served = true;
			Func<IDeviceTransportFactory, IDeviceTransportFactory> wrap = createWrapper(inner);
			return [.. ((IEnumerable<IDeviceTransportFactory>)factories!).Select(wrap)];
		}
	}
}
