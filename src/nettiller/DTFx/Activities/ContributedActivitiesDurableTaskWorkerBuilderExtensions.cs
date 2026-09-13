// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Extension methods with which a package contributes its own activities and orchestrations to the Durable Task worker, checked against the name policy of NetTiller and against every other registration.
/// </summary>
/// <remarks>
/// <para>
/// A package that adds activities for network devices registers them with <see cref="AddContributedActivities"/> and its orchestrations with <see cref="AddContributedOrchestrations"/>, and not with the engine's own
/// <c>AddAnnotatedActivitiesFromInterface</c> and <c>AddAnnotatedOrchestrationsFrom</c>. The engine does not refuse a name and version that is registered twice when it is registered: it keeps both and refuses them when the worker is
/// built, at the start of the host, with a message that names no package. These methods refuse at registration, and name the package.
/// </para>
/// <para>
/// <b>The name policy.</b> The name of every activity and orchestration starts with the pack of the package and a slash, and no first-party work uses the pack (<see cref="ContributedNames"/>). A registration that breaks the policy, or
/// that clashes with a registration of another package, throws and registers nothing.
/// </para>
/// <para>
/// <b>Once.</b> A registration is made once for each service collection: the second call for the same pack, credential domain and contract (for an orchestration, the same class) registers nothing and returns the builder. The first call is
/// recorded only after the engine accepted it.
/// </para>
/// <para>
/// <b>Limits.</b> The methods are guard rails and not a sandbox: they do not stop a package from registering through the engine's own methods, and they find a clash with a registration that is not a contribution (the built-in activities,
/// the host's own) from the creators in the service collection, which carry no owner. The Durable Task worker passes an activity no cancellation token and does not cancel it when it stops: an activity's own deadline (<see cref="DeviceActivityRunOptions.Timeout"/>)
/// is the only bound on how long it runs.
/// </para>
/// </remarks>
/// <seealso cref="DeviceActivityContext"/>
/// <seealso cref="DeviceActivityRunner"/>
public static class ContributedActivitiesDurableTaskWorkerBuilderExtensions
{
	/// <summary>
	/// Registers the activities of an interface and of the interfaces it extends, created with the NetTiller client and runner of a credential domain.
	/// </summary>
	/// <typeparam name="TActivities">The interface whose methods carry <c>[Activity]</c> attributes. The methods of the interfaces it extends, at any depth, are registered with its own, and the name policy and the clash checks apply to them too.</typeparam>
	/// <param name="builder">The worker builder.</param>
	/// <param name="pack">The pack of the package: letters and digits that start with a letter, which no first-party work reserves. The name of every activity starts with it and a slash.</param>
	/// <param name="owner">The owner of the package: a constant, the full name of its assembly (never read from the type), in the name grammar of the feature model.</param>
	/// <param name="serviceKey">The service key of the credential domain whose client, options and secrets the activities use, and the prefix of their runtime names (<c>&lt;key&gt;/&lt;name&gt;</c>), or <see langword="null"/> for the default domain. Not blank, with no slash, and not a word that first-party work reserves.</param>
	/// <param name="create">Creates the activities from the context of one resolution. It is called each time the container resolves <typeparamref name="TActivities"/> for the key, and must not keep the context.</param>
	/// <returns>The <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="pack"/>, <paramref name="owner"/> or <paramref name="create"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <typeparamref name="TActivities"/> is not an interface, or neither it nor an interface it extends declares an activity; <paramref name="owner"/> is not in the name grammar; <paramref name="pack"/> is malformed or reserved; <paramref name="serviceKey"/> is blank, holds a slash or is a reserved word; or the name or
	/// version of an activity breaks the name policy. The messages are fixed text.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// Another owner holds the pack; the name and version of an activity is already registered, by another contributing package (the message names both packages), by the built-in activities or by the host (the message says another package or the host);
	/// two names derive one telemetry operation; or an activity derives an operation of a built-in activity.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The method registers what the activities share (the options, their validator and the telemetry, with <c>TryAdd</c>, binding nothing), registers <typeparamref name="TActivities"/> for the key with <c>TryAdd</c> so that a registration of the host
	/// wins, and registers the annotated methods with the worker. A host binds the options of the credential domain itself:
	/// <c>services.AddOptions&lt;NetTillerActivityOptions&gt;(key).BindConfiguration("&lt;section&gt;:Activities")</c>. The activities are created through <paramref name="create"/> and so see the options at the time they are resolved,
	/// but the defaults apply until the host binds them, among them <see cref="NetTillerActivityOptions.AllowRequestConnectionOverride"/> set to <see langword="false"/>.
	/// </para>
	/// <para>
	/// The credential domain must be registered with <c>AddNetTiller</c> for the same key: <see cref="DeviceActivityContext.Client"/> is the client registered for it. A package whose verb calls this method calls <c>AddNetTiller</c> first.
	/// </para>
	/// <para>
	/// Every name is checked, against the policy, the registrations of the other packages, the operations of the built-in activities and the creators of the collection, before the first activity is registered, so a call that is refused for one of these
	/// registers nothing. What is left is the engine: an error of the engine after it registered some of the activities of the interface leaves those activities registered, and leaves the contract, the shared services and the record of the core unwritten;
	/// a later call for the same activities is then refused, because the activities that were registered clash with it. The registration error aborts the start of the host, and a corrected retry in the same process is not promised.
	/// </para>
	/// </remarks>
	public static IDurableTaskWorkerBuilder AddContributedActivities<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)] TActivities>(
		this IDurableTaskWorkerBuilder builder,
		string pack,
		string owner,
		string? serviceKey,
		Func<DeviceActivityContext, TActivities> create)
		where TActivities : class
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(pack);
		ArgumentNullException.ThrowIfNull(owner);
		ArgumentNullException.ThrowIfNull(create);

		Type contract = typeof(TActivities);
		if (!contract.IsInterface)
		{
			throw new ArgumentException("The activities must be declared by an interface.", nameof(TActivities));
		}

		IReadOnlyList<(string Name, string Version)> names = ContributedRegistrations.ReadActivities(contract);
		_ = Contributions.TryRegister(
			builder.Services,
			builder.Services,
			ContributionKind.Activity,
			pack,
			owner,
			serviceKey,
			contract,
			names,
			() =>
			{
				string[] activityNames = [.. names.Select(static entry => entry.Name)];
				ContributedRegistrations.RejectBuiltInOperations(activityNames);
				ContributedRegistrations.RejectRegistered<TaskActivity>(builder.Services, serviceKey, owner, names);

				_ = builder.AddAnnotatedActivitiesFromInterface(contract, serviceKey);
				NetTillerActivityRegistration.AddSharedActivityServices(builder.Services);
				if (serviceKey is null)
				{
					builder.Services.TryAddTransient(provider => create(NetTillerActivityRegistration.CreateDeviceContext(provider, null, activityNames)));
				}
				else
				{
					builder.Services.TryAddKeyedTransient(serviceKey, (provider, key) => create(NetTillerActivityRegistration.CreateDeviceContext(provider, (string)key!, activityNames)));
				}
			});

		return builder;
	}

	/// <summary>
	/// Registers orchestration classes that a package contributes.
	/// </summary>
	/// <param name="builder">The worker builder.</param>
	/// <param name="pack">The pack of the package: letters and digits that start with a letter, which no first-party work reserves. The name of every orchestration starts with it and a slash.</param>
	/// <param name="owner">The owner of the package: a constant, the full name of its assembly (never read from the type), in the name grammar of the feature model.</param>
	/// <param name="orchestrationTypes">The orchestration classes. Each must be concrete, derive from <c>TaskOrchestration</c> and carry its own <c>[Orchestration]</c> attribute with a name and a version; an attribute that only a base class carries does not count.</param>
	/// <returns>The <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="pack"/>, <paramref name="owner"/> or <paramref name="orchestrationTypes"/> is <see langword="null"/>, or one of the types is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="orchestrationTypes"/> is empty; <paramref name="owner"/> is not in the name grammar; <paramref name="pack"/> is malformed or reserved; or the name or version of an orchestration breaks the name policy. The messages are fixed text.</exception>
	/// <exception cref="InvalidOperationException">
	/// A type is abstract, does not derive from <c>TaskOrchestration</c> or has no <c>[Orchestration]</c> attribute of its own (an attribute that only a base class carries does not count); another owner holds the pack; or the name and version of
	/// an orchestration is already registered, by the same or another contributing package, or by another class of the call (the message names both) or by the built-in orchestrations or the host (the message says another package or the host).
	/// </exception>
	/// <remarks>
	/// <para>
	/// Every class is checked before any is registered: its attribute, the name policy, a clash with the registration of an earlier call, a clash between two classes of the call, and a clash with a registration of the host or of the built-in
	/// orchestrations. A call that is refused for one of these registers nothing and records nothing, whichever class of the call is the one that is refused. A class is registered once for each service collection: a second call for the class, and
	/// a class that is named twice in one call, register it once.
	/// </para>
	/// <para>
	/// What the checks do not cover is the engine and the other callers of the collection. The classes are registered one after the other, so an error of the engine at one class leaves the classes before it registered; and a name that another
	/// caller registers between the checks and the registration is refused by the registry of the core when that caller used it, which leaves the classes before it registered, and by the engine when the worker is built otherwise. A registration
	/// error aborts the start of the host, so a corrected retry in the same process is not promised.
	/// </para>
	/// <para>
	/// An orchestration is registered under its name, without a service key. It reaches the devices through the activities of the credential domain that it names in its requests.
	/// </para>
	/// </remarks>
	public static IDurableTaskWorkerBuilder AddContributedOrchestrations(this IDurableTaskWorkerBuilder builder, string pack, string owner, params IReadOnlyList<Type> orchestrationTypes)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(pack);
		ArgumentNullException.ThrowIfNull(owner);
		ArgumentNullException.ThrowIfNull(orchestrationTypes);

		if (orchestrationTypes.Count == 0)
		{
			throw new ArgumentException("At least one orchestration class is required.", nameof(orchestrationTypes));
		}

		List<(Type Type, string Name, string Version)> entries = [];
		foreach (Type type in orchestrationTypes)
		{
			ArgumentNullException.ThrowIfNull(type, nameof(orchestrationTypes));

			(string name, string version) = ContributedRegistrations.ReadOrchestration(type);
			entries.Add((type, name, version));
		}

		foreach ((Type type, string name, string version) in ContributedRegistrations.CheckOrchestrations(builder.Services, pack, owner, entries))
		{
			_ = Contributions.TryRegister(
				builder.Services,
				builder.Services,
				ContributionKind.Orchestration,
				pack,
				owner,
				null,
				type,
				[(name, version)],
				() =>
				{
					_ = builder.AddAnnotatedOrchestrationsFrom(type);
				});
		}

		return builder;
	}
}
