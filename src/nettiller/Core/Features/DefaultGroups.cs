// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The default groups of a service collection: the groups that NetTiller.Core supplies, and the contribution that puts each of them in the set of the collection.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="DefaultGroup"/> enters the set of a collection with <see cref="Contribute"/>. The first <c>AddNetTiller</c> of the collection applies the groups in the order they were contributed, the groups of NetTiller.Core first, and each group
/// is applied once for the collection, whoever calls <c>AddNetTiller</c> and however often. A group that is contributed after that call is applied at once when it belongs to the whole container; a group of a credential domain is applied at the
/// next <c>AddNetTiller</c> for each of its keys.
/// </para>
/// <para>
/// <c>RemoveDefaults</c> removes the groups that have a remover and leaves the others alone: a group without a remover goes only with a verb of its own, which says what the removal means; the built-in redaction group has neither, and cannot be
/// removed. A group that was removed is never applied again, by a later <c>AddNetTiller</c> or by a second contribution of the same group.
/// </para>
/// <para>
/// What a group puts in force is listed in the catalog under the owner that its own verbs record. A group may record nothing, and then the catalog does not list it: the group of the fleet runner registers a service only. The contribution itself
/// writes nothing to the feature log, and adds nothing to the collection but the record that the collection keeps of its groups.
/// </para>
/// </remarks>
internal static class DefaultGroups
{
	/// <summary>The name of the group that registers the detector of device types over the signatures of the drivers.</summary>
	internal const string SIGNATURE_DETECTOR = "signature-detector";

	/// <summary>The name of the group that registers the in-process lease coordinator.</summary>
	internal const string IN_PROCESS_LEASES = "in-process-leases";

	/// <summary>The name of the group that adds the file transcript sink of the session log directory.</summary>
	internal const string FILE_TRANSCRIPT_SINK = "file-transcript-sink";

	/// <summary>The name of the group that registers the fleet runner of a credential domain.</summary>
	internal const string FLEET_RUNNER = "fleet-runner";

	// The factories are kept, so that the removal of the group can tell the registration it made from one that the host made: a delegate that is stored in a descriptor is the delegate that was given to the registration.
	private static readonly Func<IServiceProvider, FleetRunner> _fleetRunnerFactory = CreateFleetRunner;

	private static readonly Func<IServiceProvider, object?, FleetRunner> _keyedFleetRunnerFactory = CreateKeyedFleetRunner;

	/// <summary>Gets the groups of NetTiller.Core.</summary>
	/// <value>The groups in the order they are applied; the exclusive defaults have no remover.</value>
	/// <remarks>
	/// <para>
	/// A group belongs here only when NetTiller.Core can supply it by itself. A driver or a template pack that a vendor project supplies is not a default group: Core cannot call a vendor project, so a host selects those explicitly.
	/// </para>
	/// <para>
	/// The signature detector and the in-process lease are exclusive defaults, so neither has a remover: <c>RemoveDefaults</c> leaves them alone, and a host replaces them by selecting another detector or another coordinator. They fill a place
	/// only when nothing holds it, as a <c>TryAdd</c> does, so that what the host registered before <c>AddNetTiller</c> outranks them (and is not listed, because the catalog lists what the verbs recorded) and a selection of the host after it
	/// replaces them. The feature catalog lists both. The detector is selected with its own verb (<see cref="DetectorBuilderExtensions.UseSignatureDetector"/>), a selection of the default domain, and a later selection of the host is recorded as a
	/// replacement with information. The lease is a choice of the whole container that no builder made, so it is listed as a default (<see cref="FeatureOperations.SelectDefault"/>) and not as a selection: a coordinator that a host selects
	/// afterwards, from the default builder or from a keyed one, replaces it without a finding and is no conflict of two builders, which the first selection of a host from a keyed builder would otherwise be. The feature log sees only the
	/// builder methods, so a detector or a coordinator that the host registers directly in the service collection after <c>AddNetTiller</c> is the service the container uses, while the catalog goes on listing the default; a verb of a builder is what
	/// keeps the catalog true.
	/// </para>
	/// <para>
	/// The file transcript sink is a group of a credential domain, applied once for each service key, and one of the groups that <c>RemoveDefaults</c> removes. It registers nothing with the container: the sink is made from the options of the
	/// domain when the client is made, so the group is the record that the sink is in force (<see cref="TelemetryBuilderExtensions.AddFileTranscriptSink"/>), which <see cref="TelemetryBuilderExtensions.RemoveFileTranscriptSink"/> reverses.
	/// </para>
	/// <para>
	/// The fleet runner is a group of a credential domain, applied once for each service key, and one of the groups that <c>RemoveDefaults</c> removes. It registers <see cref="FleetRunner"/> as a singleton over the client of its domain (the client with
	/// the same service key, and the client without one for the default domain), made when it is first asked for, so a host that never asks for it never makes it. As a <c>TryAdd</c> does, it leaves a runner that the host registered before
	/// <c>AddNetTiller</c> in its place, and its removal takes out only the registration that the group made, so a runner of the host stays. The group records nothing in the feature catalog: the runner is a service of the library and not a feature
	/// that a seam holds.
	/// </para>
	/// <para>
	/// The built-in volatile-line rules and the built-in redaction rules are groups of the container (<c>ConfigDefaultGroups</c>). <c>RemoveDefaults</c> removes the first, and leaves the second alone: a security group has no remover and no verb takes it out.
	/// </para>
	/// <para>
	/// These groups reach a collection through <see cref="Contribute"/>: when the latch of a collection is made, each of them is contributed to it, in this order and ahead of any group that is contributed later, so every group passes the same check
	/// of the name, the scope and the applier, is refused a name that is taken in the same way, and is applied with the same rules.
	/// </para>
	/// </remarks>
	internal static IReadOnlyList<DefaultGroup> Core { get; } =
	[
		// The detector is selected with its verb, which records it for the default domain, unless the host registered a detector of the default domain before AddNetTiller: that one keeps its place and nothing is recorded. A detector
		// registered for a key does not hold the place of the default domain, as it never did for a TryAdd.
		new(SIGNATURE_DETECTOR, FeatureScope.Container, static builder =>
		{
			if (!HoldsUnkeyed<IDeviceTypeDetector>(builder.Services))
			{
				_ = builder.UseSignatureDetector();
			}
		}),

		// The default coordinator is a factory that nothing creates until a client asks for it: a coordinator registered before this call keeps its place and nothing is listed, and UseLeaseCoordinator removes this registration, so a
		// coordinator that a package or the host registers after this call replaces the default and the default is never created. The default is listed as the choice of the library, which no builder made.
		new(IN_PROCESS_LEASES, FeatureScope.Container, static builder =>
		{
			if (!HoldsUnkeyed<IDeviceLeaseCoordinator>(builder.Services))
			{
				builder.Services.AddSingleton<IDeviceLeaseCoordinator>(CreateInProcessLeases);
				FeatureOperations.SelectDefault(builder, FeatureOwners.CORE, FeatureSeams.LEASE_COORDINATOR, FeatureNames.OfType(typeof(InProcessDeviceLeaseCoordinator)), FeatureScope.Container);
			}
		}),

		// The file sink belongs to a credential domain, so it is added once for each service key and removed by the builder of the key; the default builder removes it for the default domain only.
		new(
			FILE_TRANSCRIPT_SINK,
			FeatureScope.Domain,
			static builder => builder.ConfigureObservability(static observability => observability.AddFileTranscriptSink()),
			static builder => builder.ConfigureObservability(static observability => observability.RemoveFileTranscriptSink())),

		// The runner of a credential domain goes through the client of that domain, so it belongs to the domain, as the client does. It is registered the way the client is, with a factory that nothing calls until the runner is asked for.
		new(FLEET_RUNNER, FeatureScope.Domain, AddFleetRunner, RemoveFleetRunner),

		// The built-in rules of the configuration belong to the whole container: the volatile-line group is removed by RemoveDefaults, the redaction group, a security group, by nothing.
		ConfigDefaultGroups.BuiltInVolatileLineRules,
		ConfigDefaultGroups.BuiltInRedactionRules,
	];

	/// <summary>Contributes a default group to a service collection.</summary>
	/// <param name="services">The service collection the group is contributed to.</param>
	/// <param name="group">The group: its name, its scope, the applier and, when <c>RemoveDefaults</c> may remove it, the remover.</param>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="group"/> is <see langword="null"/>, or the name or the applier of <paramref name="group"/> is.</exception>
	/// <exception cref="ArgumentException">The name of <paramref name="group"/> is empty or white space, or a different group has the same name in the collection, whether it is a group of a package or one of NetTiller.Core.</exception>
	/// <exception cref="ArgumentOutOfRangeException">The scope of <paramref name="group"/> is not a member of <see cref="FeatureScope"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>When the group is applied.</b> Before the first <c>AddNetTiller</c> of the collection, the call only keeps the group, and the first <c>AddNetTiller</c> applies it once, after the groups that were contributed before it.
	/// After that call, a group of the whole container is applied at once, through the builder of the default domain, and a group of a credential domain is applied at the next <c>AddNetTiller</c> for each key, the default domain being one of them.
	/// A group is applied once for what it is scoped to, whatever the number of calls of <c>AddNetTiller</c> or of this method, and a group that throws while it is applied is not applied a second time on top of what it had written.
	/// </para>
	/// <para>
	/// <b>The same group, and the same name.</b> Contributing a group that is equal to one that the collection has changes nothing. Two groups are equal when their names, scopes and delegates are the same, so a group that is kept in a static field or
	/// property is the same group each time; a group that is made anew on every call, with a lambda that captures state, has new delegates each time and is a different group. A group that has the name of a different group is refused (the message of
	/// the exception says how a group stays the same), and the set of the collection is unchanged. A group that was removed by <c>RemoveDefaults</c> stays out, and contributing it again does not apply it.
	/// </para>
	/// <para>
	/// <b>The catalog.</b> The call writes nothing to the feature log. What the group puts in force is recorded by the verbs its applier calls, under the owner those verbs give. A group without a remover is left alone by <c>RemoveDefaults</c>, so it
	/// goes only with a verb of its own that says what the removal means, for instance by recording a problem.
	/// </para>
	/// <para>
	/// The collection is configure-time state: call this method while the service collection is composed, on one thread.
	/// </para>
	/// </remarks>
	internal static void Contribute(IServiceCollection services, DefaultGroup group)
	{
		ArgumentNullException.ThrowIfNull(services);

		DefaultSet.Check(group, nameof(group));
		DefaultSet.For(services).Contribute(services, group);
	}

	/// <summary>Creates the in-process lease coordinator over the clock of the container.</summary>
	/// <param name="provider">The service provider of the container.</param>
	/// <returns>A new coordinator.</returns>
	internal static InProcessDeviceLeaseCoordinator CreateInProcessLeases(IServiceProvider provider) => new(provider.GetRequiredService<TimeProvider>());

	/// <summary>Registers the fleet runner of the credential domain of a builder, unless the host registered one for that domain already.</summary>
	/// <param name="builder">The builder of the credential domain: the default builder for the default domain, and the builder of a key for a keyed domain.</param>
	/// <remarks>The runner is a singleton over the client of the domain and the clock of the container. The registration is
	/// a factory, so a container that is built with validation of its registrations does not look at the dependencies of
	/// the runner, and a host that never asks for it never makes it.</remarks>
	internal static void AddFleetRunner(INetTillerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (builder.Name is { } key)
		{
			builder.Services.TryAddKeyedSingleton(key, _keyedFleetRunnerFactory);
		}
		else
		{
			builder.Services.TryAddSingleton(_fleetRunnerFactory);
		}
	}

	/// <summary>Removes the fleet runner that the group registered for the credential domain of a builder.</summary>
	/// <param name="builder">The builder of the credential domain.</param>
	/// <remarks>
	/// Only the registration that <see cref="AddFleetRunner"/> made is removed: a runner that the host registered, which the group left in its place, stays. When the credential domain of the builder has no registration of the group, because the host's runner
	/// took its place, because an earlier removal took it out, or because the host removed it, the method finds nothing and returns: it throws nothing, writes nothing to the feature log and records no finding, because the group is not listed in the catalog
	/// and there is nothing for the log to say. A second removal therefore changes nothing.
	/// </remarks>
	internal static void RemoveFleetRunner(INetTillerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		IServiceCollection services = builder.Services;
		for (int index = services.Count - 1; index >= 0; index--)
		{
			ServiceDescriptor descriptor = services[index];
			if (descriptor.ServiceType == typeof(FleetRunner) && Equals(descriptor.ServiceKey, builder.Name) && IsRegisteredByTheGroup(descriptor))
			{
				services.RemoveAt(index);
			}
		}
	}

	private static FleetRunner CreateFleetRunner(IServiceProvider provider) => new(provider.GetRequiredService<INetTillerClient>(), provider.GetRequiredService<TimeProvider>());

	private static FleetRunner CreateKeyedFleetRunner(IServiceProvider provider, object? serviceKey) => new(provider.GetRequiredKeyedService<INetTillerClient>(serviceKey), provider.GetRequiredService<TimeProvider>());

	private static bool IsRegisteredByTheGroup(ServiceDescriptor descriptor) =>
		descriptor.IsKeyedService
			? ReferenceEquals(descriptor.KeyedImplementationFactory, _keyedFleetRunnerFactory)
			: ReferenceEquals(descriptor.ImplementationFactory, _fleetRunnerFactory);

	// What TryAdd looks at: a registration of the service type without a service key.
	private static bool HoldsUnkeyed<TService>(IServiceCollection services) =>
		services.Any(static descriptor => descriptor.ServiceType == typeof(TService) && !descriptor.IsKeyedService);
}
