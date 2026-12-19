// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The state-source seam is experimental; NetTiller.Core registers, validates and lists it itself.

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// Extension methods on the state scope that register state sources and inventory sources, take them away again, and set the order in which a platform tries the state sources.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="IStateBuilder"/>, the scope that <see cref="FeatureScopeExtensions.ConfigureState"/> opens. The sources and the order lists are shared by every credential
/// domain of the container, like the driver registry. A host reads what was registered from <see cref="StateSourceRegistry"/> and <see cref="InventorySourceRegistry"/>.
/// </para>
/// <para>
/// <b>Scope: the whole container.</b> Every verb of this class records itself in the feature log (<see cref="FeatureCatalog"/>) with the container scope, under the owner of NetTiller.Core, on the state-source seam or the
/// inventory-source seam. A call from the builder of a credential domain is information that it applies to every domain. A source that is added by type is recorded under the name of its type, because its
/// <see cref="IStateSource.Name"/> is known only once the container creates it; an inventory source that is added as an instance is recorded under its name. An inventory source of a name that another package added as an
/// instance is a problem, and the call changes nothing. Two different sources of one name, state sources or inventory sources, however they were added, are a problem when the host starts, because the registries would keep the
/// first and drop the other without a word; the check creates the sources to read their names. The verbs apply positionally, in the order of the calls.
/// </para>
/// <para>
/// <b>Experimental.</b> The three verbs of the state-source seam (<see cref="AddStateSource{TSource}"/>, <see cref="RemoveStateSource{TSource}"/> and <see cref="UpdateStateSourceOrder"/>) are experimental (diagnostic <c>GBNP0002</c>).
/// </para>
/// </remarks>
public static class NetTillerStateBuilderExtensions
{
	/// <summary>Registers a state source.</summary>
	/// <typeparam name="TSource">The source; it is created by the container as a singleton, so it must be safe for concurrent calls.</typeparam>
	/// <param name="builder">The state scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Sources are kept in the order they were registered; a platform without an order list tries them in that order. Registering the same source type again, from this or another credential domain, changes
	/// nothing, so a verb of a package that is called once per domain registers its source once. The state-source seam is experimental (diagnostic <c>GBNP0002</c>).
	/// </remarks>
	[Experimental("GBNP0002", Message = "The state-source seam is experimental: it has no state records yet and may change or be removed in a minor release.")]
	public static IStateBuilder AddStateSource<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TSource>(this IStateBuilder builder)
		where TSource : class, IStateSource
	{
		ArgumentNullException.ThrowIfNull(builder);

		_ = StateSourcePreferences.For(builder.Services);
		if (FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.STATE_SOURCE, FeatureOperations.KeyOf(builder, FeatureSeams.STATE_SOURCE, typeof(TSource)), FeatureScope.Container))
		{
			builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IStateSource, TSource>());
		}

		StateSourceNameValidator.Register(builder.Services);
		return builder;
	}

	/// <summary>Removes a state source that was registered by type.</summary>
	/// <typeparam name="TSource">The source implementation.</typeparam>
	/// <param name="builder">The state scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Every registration of the source type is removed, whoever made it. Removing a source that is not there is information, not a problem. The order lists that name the source by its <see cref="IStateSource.Name"/> keep the
	/// name, and a name that no registered source answers to is skipped when a list is used. The other sources keep their order. The state-source seam is experimental (diagnostic <c>GBNP0002</c>).
	/// </remarks>
	[Experimental("GBNP0002", Message = "The state-source seam is experimental: it has no state records yet and may change or be removed in a minor release.")]
	public static IStateBuilder RemoveStateSource<TSource>(this IStateBuilder builder)
		where TSource : class, IStateSource
	{
		ArgumentNullException.ThrowIfNull(builder);

		_ = RemoveRegistrations(builder.Services, typeof(IStateSource), static (descriptor, type) => HoldsType(descriptor, type), typeof(TSource));
		_ = FeatureOperations.Remove(builder, FeatureOwners.CORE, FeatureSeams.STATE_SOURCE, FeatureOperations.KeyOf(builder, FeatureSeams.STATE_SOURCE, typeof(TSource)), FeatureScope.Container);
		return builder;
	}

	/// <summary>Registers an inventory source.</summary>
	/// <typeparam name="TSource">The source; it is created by the container as a singleton, so it must be safe for concurrent calls.</typeparam>
	/// <param name="builder">The state scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Sources are kept in the order they were registered and are shared by every credential domain; a host reads them from <see cref="InventorySourceRegistry"/>. Registering the same source type again, from this or another
	/// credential domain, changes nothing, so a verb of a package that is called once per domain registers its source once. A type that needs two configurations (two files) is registered by instance, with
	/// <see cref="AddInventorySource(IStateBuilder, IDeviceInventorySource)"/>.
	/// </remarks>
	public static IStateBuilder AddInventorySource<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TSource>(this IStateBuilder builder)
		where TSource : class, IDeviceInventorySource
	{
		ArgumentNullException.ThrowIfNull(builder);

		AddInventoryRegistry(builder.Services);
		if (FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.INVENTORY_SOURCE, FeatureOperations.KeyOf(builder, FeatureSeams.INVENTORY_SOURCE, typeof(TSource)), FeatureScope.Container))
		{
			builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IDeviceInventorySource, TSource>());
		}

		StateSourceNameValidator.Register(builder.Services);
		return builder;
	}

	/// <summary>Registers an inventory source that was created by the caller.</summary>
	/// <param name="builder">The state scope builder.</param>
	/// <param name="source">The source; it is used as a singleton, so it must be safe for concurrent calls.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="source"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Sources are kept in the order they were registered and are shared by every credential domain. Registering the same instance again changes nothing. Unlike the registration by type, two instances of one type are both
	/// registered, because instances of one type differ by their configuration (a source for each of two files); give each its own <see cref="IDeviceInventorySource.Name"/>, since of two sources with one name only the first
	/// registered is used, and a source of a name that another package registered is a problem. The container does not dispose an instance it was given.
	/// </remarks>
	public static IStateBuilder AddInventorySource(this IStateBuilder builder, IDeviceInventorySource source)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(source);

		AddInventoryRegistry(builder.Services);
		if (FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.INVENTORY_SOURCE, KeyOf(builder, source), FeatureScope.Container)
			&& !builder.Services.Any(descriptor => !descriptor.IsKeyedService && descriptor.ServiceType == typeof(IDeviceInventorySource) && ReferenceEquals(descriptor.ImplementationInstance, source)))
		{
			builder.Services.AddSingleton(source);
		}

		StateSourceNameValidator.Register(builder.Services);
		return builder;
	}

	/// <summary>Registers the inventory source that lists the devices of the <c>NetTiller:Inventory</c> configuration section.</summary>
	/// <param name="builder">The state scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>The call is the same as <see cref="AddConfigurationInventorySource(IStateBuilder, DeviceInventoryConfigurationOptions)"/> with the default options.</remarks>
	public static IStateBuilder AddConfigurationInventorySource(this IStateBuilder builder) => AddConfigurationInventorySource(builder, new DeviceInventoryConfigurationOptions());

	/// <summary>Registers an inventory source that lists the devices of a configuration section.</summary>
	/// <param name="builder">The state scope builder.</param>
	/// <param name="options">The section, the name of the source and its limits.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The section path is blank or the name is not valid; the message does not quote them, and nothing is registered.</exception>
	/// <exception cref="ArgumentOutOfRangeException">A limit is outside its range (see <see cref="DeviceInventoryConfigurationOptions"/>); nothing is registered.</exception>
	/// <remarks>
	/// <para>
	/// The source reads the <c>IConfiguration</c> of the container when the container creates it, so the host must provide one (every ASP.NET Core and Generic Host application does), as it must for <c>AddNetTiller</c> with a configuration
	/// section; a container without one fails when the sources are created. The source is a singleton, shared by every credential domain, and is recorded in the feature log under its name. The options are checked when the verb is called.
	/// </para>
	/// <para>
	/// Calling the verb again with a source of the same name changes nothing; give each section its own <see cref="DeviceInventoryConfigurationOptions.Name"/>. The source is not a default group, so the defaults neither add nor remove it. A
	/// registration that this verb made is not removed by <see cref="RemoveInventorySource{TSource}(IStateBuilder)"/> or by <see cref="RemoveInventorySource(IStateBuilder, IDeviceInventorySource)"/>: removing an instance whose name is the name of
	/// the source of this verb (<c>configuration</c> by default) records a removal in the feature log, but the registration of the verb stays and the container still resolves the source, so the log and the container then disagree. A host that
	/// wants to be able to take the source away creates a <see cref="ConfigurationDeviceInventorySource"/> itself and registers the instance with <see cref="AddInventorySource(IStateBuilder, IDeviceInventorySource)"/>.
	/// </para>
	/// <para>
	/// The verb resolves the raw <c>IConfiguration</c> of the container, which is an exception to the rule that a component reads options and never the raw configuration, because the source reads the live section on every call and refuses the members that a binder would ignore.
	/// </para>
	/// </remarks>
	public static IStateBuilder AddConfigurationInventorySource(this IStateBuilder builder, DeviceInventoryConfigurationOptions options)
	{
		ArgumentNullException.ThrowIfNull(builder);

		ConfigurationDeviceInventorySource.Validate(options);

		AddInventoryRegistry(builder.Services);
		if (FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.INVENTORY_SOURCE, options.Name, FeatureScope.Container))
		{
			builder.Services.AddSingleton<IDeviceInventorySource>(provider => new ConfigurationDeviceInventorySource(provider.GetRequiredService<IConfiguration>(), options));
		}

		StateSourceNameValidator.Register(builder.Services);
		return builder;
	}

	/// <summary>Removes an inventory source that was registered by type.</summary>
	/// <typeparam name="TSource">The source implementation.</typeparam>
	/// <param name="builder">The state scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Every registration of the source type that was made by type is removed, whoever made it; a source that was added as an instance is removed with <see cref="RemoveInventorySource(IStateBuilder, IDeviceInventorySource)"/>.
	/// Removing a source that is not there is information, not a problem. The other sources keep their order.
	/// </remarks>
	public static IStateBuilder RemoveInventorySource<TSource>(this IStateBuilder builder)
		where TSource : class, IDeviceInventorySource
	{
		ArgumentNullException.ThrowIfNull(builder);

		_ = RemoveRegistrations(builder.Services, typeof(IDeviceInventorySource), static (descriptor, type) => descriptor.ImplementationType == type, typeof(TSource));
		_ = FeatureOperations.Remove(builder, FeatureOwners.CORE, FeatureSeams.INVENTORY_SOURCE, FeatureOperations.KeyOf(builder, FeatureSeams.INVENTORY_SOURCE, typeof(TSource)), FeatureScope.Container);
		return builder;
	}

	/// <summary>Removes an inventory source that was registered as an instance.</summary>
	/// <param name="builder">The state scope builder.</param>
	/// <param name="source">The instance that was registered; it is found by reference, as <see cref="AddInventorySource(IStateBuilder, IDeviceInventorySource)"/> finds it.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="source"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Removing a source that is not there is information, not a problem. The other sources keep their order. The container does not dispose the instance, which stays with the caller.
	/// </remarks>
	public static IStateBuilder RemoveInventorySource(this IStateBuilder builder, IDeviceInventorySource source)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(source);

		_ = RemoveRegistrations(builder.Services, typeof(IDeviceInventorySource), static (descriptor, instance) => ReferenceEquals(descriptor.ImplementationInstance, instance), source);
		_ = FeatureOperations.Remove(builder, FeatureOwners.CORE, FeatureSeams.INVENTORY_SOURCE, KeyOf(builder, source), FeatureScope.Container);
		return builder;
	}

	/// <summary>Sets the order in which a platform tries the state sources.</summary>
	/// <param name="builder">The state scope builder.</param>
	/// <param name="deviceType">The device type of the platform, as registered in the driver registry, for example <c>cisco_ios</c>; compared ignoring case.</param>
	/// <param name="sourceNames">The names of the sources (<see cref="IStateSource.Name"/>), most preferred first.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="sourceNames"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="deviceType"/> is blank, <paramref name="sourceNames"/> is empty, or a name in it is not valid (the message does not quote it).</exception>
	/// <remarks>
	/// <para>
	/// The list replaces the list that was set for the device type before, so a host overrides what a package set by calling this after the package. The call is positional, like every verb: it is made after the sources it orders were
	/// added. A name that no registered source answers to is skipped when the list is used, on purpose: a list is often written for the sources that a host installs on some machines only, and a source that is not installed
	/// must not stop the others from being tried; a device type without a list tries every registered source in registration order.
	/// </para>
	/// <para>
	/// A source added by type is known to the feature log by its type, and its name only once the container creates it, so the call cannot tell whether a name belongs to a source. It therefore reports a problem, with fixed
	/// text, for each name only when the container holds no state source at all: an order over nothing does nothing, and a verb that the host called must not do nothing without saying so. Otherwise each name is recorded as
	/// an update of the state-source seam. The state-source seam is experimental (diagnostic <c>GBNP0002</c>).
	/// </para>
	/// </remarks>
	[Experimental("GBNP0002", Message = "The state-source seam is experimental: it has no state records yet and may change or be removed in a minor release.")]
	public static IStateBuilder UpdateStateSourceOrder(this IStateBuilder builder, string deviceType, params IEnumerable<string> sourceNames)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceType);
		ArgumentNullException.ThrowIfNull(sourceNames);

		string[] names = [.. sourceNames];
		if (names.Length == 0)
		{
			throw new ArgumentException("An order list names at least one state source.", nameof(sourceNames));
		}

		if (names.Any(static name => !FeatureNames.IsValidName(name)))
		{
			throw new ArgumentException("A state source name has 1 to 64 letters, digits, dots, hyphens or underscores.", nameof(sourceNames));
		}

		bool holdsSource = HoldsStateSource(builder.Services);
		foreach (string name in names.Distinct(StringComparer.OrdinalIgnoreCase))
		{
			if (holdsSource)
			{
				FeatureOperations.UpdateBuiltIn(builder, FeatureOwners.CORE, FeatureSeams.STATE_SOURCE, name, FeatureScope.Container);
			}
			else
			{
				FeatureOperations.ReportNothingToUpdate(builder, FeatureOwners.CORE, FeatureSeams.STATE_SOURCE, name, FeatureScope.Container);
			}
		}

		StateSourcePreferences.For(builder.Services).Set(deviceType, names);
		return builder;
	}

	private static void AddInventoryRegistry(IServiceCollection services) =>
		services.TryAddSingleton(static provider => new InventorySourceRegistry(provider.GetServices<IDeviceInventorySource>()));

	// An instance is known by its name when the name is usable; a name that is not usable still fails the creation of the registry, as it always did, so the log falls back to the type.
	private static string KeyOf(IStateBuilder builder, IDeviceInventorySource source) => FeatureNames.IsValidName(source.Name) ? source.Name : FeatureOperations.KeyOf(builder, FeatureSeams.INVENTORY_SOURCE, source.GetType());

	// A registration holds a type when it names the type or holds an instance of exactly that type.
	private static bool HoldsType(ServiceDescriptor descriptor, Type type) => (descriptor.ImplementationInstance?.GetType() ?? descriptor.ImplementationType) == type;

	private static bool HoldsStateSource(IServiceCollection services) =>
		FeatureLog.Find(services)?.Effective().Any(static record => string.Equals(record.Seam, FeatureSeams.STATE_SOURCE, StringComparison.OrdinalIgnoreCase)) == true
		|| services.Any(static descriptor => !descriptor.IsKeyedService && descriptor.ServiceType == typeof(IStateSource));

	private static bool RemoveRegistrations<TTarget>(IServiceCollection services, Type serviceType, Func<ServiceDescriptor, TTarget, bool> matches, TTarget target)
	{
		bool removed = false;
		for (int index = services.Count - 1; index >= 0; index--)
		{
			if (services[index].ServiceType == serviceType && !services[index].IsKeyedService && matches(services[index], target))
			{
				services.RemoveAt(index);
				removed = true;
			}
		}

		return removed;
	}
}
