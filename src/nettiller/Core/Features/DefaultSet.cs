// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The latch of the default groups of one service collection: it remembers which groups were applied, so that each group is applied once and a group that was removed is never applied again.
/// </summary>
/// <remarks>
/// <para>
/// One latch lives in a service collection, found by looking for its instance among the descriptors (the collection is the only state a builder has), the way the feature log is found. The first <c>AddNetTiller</c> of a collection, or the first
/// contribution of a group (<see cref="DefaultGroups.Contribute"/>), whichever comes first, creates it: the latch is registered empty, and the groups of NetTiller.Core (<see cref="DefaultGroups.Core"/>) are contributed to it with that same
/// call. The first <c>AddNetTiller</c> applies the groups, and every later call finds the latch and applies only what it
/// has not applied yet. A group of the container is applied once for the collection, whatever the key of the call that
/// came first; a group of a credential domain is applied once for each key, and the
/// default domain is the key <see langword="null"/>. This is why <c>RemoveDefaults</c> followed by the <c>AddNetTiller</c> that the step layers call themselves does not bring a group back.
/// </para>
/// <para>
/// Every group enters the one list through the same call (<see cref="DefaultGroups.Contribute"/>): the groups of NetTiller.Core first, when the latch is made, and any group that is contributed later behind them, in the order they were contributed, so all of them pass
/// the same check of the name, the scope and the applier. A group that is contributed once the first <c>AddNetTiller</c> has run is applied at once when it belongs to the container, through the builder of the default domain; a group of a credential
/// domain waits for the next <c>AddNetTiller</c> of each key. A group is the same group as one the latch has when the two are equal, which is when their names, scopes and delegates are the same, and a different group with a taken name is refused.
/// </para>
/// <para>
/// A group is applied right away, when <c>AddNetTiller</c> runs, so what a host adds afterwards lands behind it in the collection and applies in the order of the calls. A group is marked as applied before it runs, so one that throws is not
/// applied a second time on top of what it had written. The latch writes nothing to the feature log itself: a group records what it does through the verbs it calls, or records nothing, as the registrations it makes decide.
/// </para>
/// <para>
/// The latch is configure-time state, like the feature log and the rule registries: it is read and written while the collection is composed, on one thread. The latch is a registration of its own in the collection (an instance of this internal
/// type), which no service of NetTiller resolves.
/// </para>
/// </remarks>
internal sealed class DefaultSet
{
	// The fixed text of the refusal of a different group that has a name the set has: the hint is what a package that makes its group anew, with new delegates, on each call needs to know.
	private const string DUPLICATE_NAME_MESSAGE = "Two default groups have the same name. A group counts as the same group only when its name, its scope and its delegates are the same, so keep the group in a static field or property and contribute that one; a group made anew with new delegates on every call is a different group.";

	private readonly HashSet<(string Group, string? Key)> _applied = [];

	private readonly List<DefaultGroup> _groups = [];

	private bool _ran;

	/// <summary>Initializes a new instance of the <see cref="DefaultSet"/> class over a set of groups.</summary>
	/// <param name="groups">The groups, in the order they are applied.</param>
	/// <exception cref="ArgumentNullException"><paramref name="groups"/>, one of the groups, or the name or the applier of a group is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A group has an empty or white-space name, or has a name that another group of the set has.</exception>
	/// <exception cref="ArgumentOutOfRangeException">A group has a scope that is not a member of <see cref="FeatureScope"/>.</exception>
	internal DefaultSet(IEnumerable<DefaultGroup> groups)
	{
		ArgumentNullException.ThrowIfNull(groups);

		foreach (DefaultGroup group in groups)
		{
			Admit(group, nameof(groups));
		}
	}

	/// <summary>Gets the groups, in the order they are applied.</summary>
	/// <value>The groups of the set: the groups it was made over, then the groups that were contributed, in the order they were contributed.</value>
	internal IReadOnlyList<DefaultGroup> Groups => _groups;

	/// <summary>Checks that a group can be applied: it is there, it has a name and an applier, and its scope is a member of <see cref="FeatureScope"/>.</summary>
	/// <param name="group">The group.</param>
	/// <param name="parameterName">The name of the parameter that holds the group or the groups, which an exception about the scope names.</param>
	/// <exception cref="ArgumentNullException"><paramref name="group"/>, its name or its applier is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The name of <paramref name="group"/> is empty or white space.</exception>
	/// <exception cref="ArgumentOutOfRangeException">The scope of <paramref name="group"/> is not a member of <see cref="FeatureScope"/>.</exception>
	/// <remarks>The check is made before a latch is made for a contribution, so that a contribution that is refused for what the group is leaves the collection as it was.</remarks>
	internal static void Check([NotNull] DefaultGroup? group, string parameterName)
	{
		ArgumentNullException.ThrowIfNull(group);
		ArgumentException.ThrowIfNullOrWhiteSpace(group.Name);
		ArgumentNullException.ThrowIfNull(group.Apply);
		if (!Enum.IsDefined(group.Scope))
		{
			throw new ArgumentOutOfRangeException(parameterName, "The scope of a default group is not a member of its enumeration.");
		}
	}

	/// <summary>Finds the latch of a service collection without creating it.</summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The latch of <paramref name="services"/>, or <see langword="null"/> when no <c>AddNetTiller</c> placed one.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	internal static DefaultSet? Find(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		foreach (ServiceDescriptor descriptor in services)
		{
			if (descriptor.ServiceType == typeof(DefaultSet) && descriptor.ImplementationInstance is DefaultSet existing)
			{
				return existing;
			}
		}

		return null;
	}

	/// <summary>Finds the latch of a service collection, or creates it, registers it, and contributes the groups of NetTiller.Core to it.</summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The latch of <paramref name="services"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>The latch is registered empty before the first group is contributed, so that the contribution of a group,
	/// which looks the latch up by way of <see cref="DefaultGroups.Contribute"/>, finds it and does not make another. The
	/// groups of NetTiller.Core are contributed in the order of <see cref="DefaultGroups.Core"/>, and nothing is applied
	/// here: the first <c>AddNetTiller</c> applies the groups.</remarks>
	internal static DefaultSet For(IServiceCollection services)
	{
		if (Find(services) is { } existing)
		{
			return existing;
		}

		DefaultSet set = new([]);
		_ = services.AddSingleton(set);
		foreach (DefaultGroup group in DefaultGroups.Core)
		{
			DefaultGroups.Contribute(services, group);
		}

		return set;
	}

	/// <summary>Finds the latch of a service collection, or creates it over the groups given and registers it.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="groups">The groups of a latch that has to be created, in the order they are applied; a latch that the collection has already keeps its own groups.</param>
	/// <returns>The latch of <paramref name="services"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>, or a latch has to be created and <paramref name="groups"/> is.</exception>
	/// <remarks>The overload with groups is for a collection that is composed with groups other than those of NetTiller.Core, which a collection gets by seeding its latch before the first <c>AddNetTiller</c>.</remarks>
	internal static DefaultSet For(IServiceCollection services, IReadOnlyList<DefaultGroup> groups)
	{
		if (Find(services) is { } existing)
		{
			return existing;
		}

		DefaultSet set = new(groups);
		_ = services.AddSingleton(set);
		return set;
	}

	/// <summary>Keeps a group that is contributed, those of NetTiller.Core among them, and applies it at once when it belongs to the container and the first <c>AddNetTiller</c> has run.</summary>
	/// <param name="services">The service collection the latch lives in, which a group that is applied at once is applied to.</param>
	/// <param name="group">The group.</param>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="group"/> is <see langword="null"/>, or the name or the applier of <paramref name="group"/> is.</exception>
	/// <exception cref="ArgumentException">The name of <paramref name="group"/> is empty or white space, or a different group of the set has the same name.</exception>
	/// <exception cref="ArgumentOutOfRangeException">The scope of <paramref name="group"/> is not a member of <see cref="FeatureScope"/>.</exception>
	/// <remarks>
	/// A group that is equal to one the set has changes nothing, even after the group was applied or removed. A group of a credential domain is never applied here: it is applied by
	/// the next <see cref="Apply"/> for each key. A group that is applied here is marked first, so that the pass of <see cref="Apply"/> that is running, when the contribution is made by the applier of another group, does not apply it a second time.
	/// </remarks>
	internal void Contribute(IServiceCollection services, DefaultGroup group)
	{
		ArgumentNullException.ThrowIfNull(services);

		if (_groups.Contains(group))
		{
			return;
		}

		Admit(group, nameof(group));
		if (_ran && group.Scope == FeatureScope.Container)
		{
			ApplyOnce(services, group, null);
		}
	}

	/// <summary>Applies the groups that were not applied yet for a service key.</summary>
	/// <param name="services">The service collection the groups are applied to.</param>
	/// <param name="key">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>The groups are applied in the order of the set, the groups that were contributed while the pass runs
	/// included. A group of the container is given a builder without a name, so its verbs do not report that they apply to
	/// every domain, which is what a group of the container does; a group of a credential domain is given the builder of
	/// <paramref name="key"/>. An exception of a group reaches the caller, and what the earlier groups did stays
	/// done.</remarks>
	internal void Apply(IServiceCollection services, string? key)
	{
		ArgumentNullException.ThrowIfNull(services);

		_ran = true;

		// By index, not by enumerator: the applier of a group may contribute a group, which lands behind this one and is reached by the same pass unless the contribution applied it already.
		for (int index = 0; index < _groups.Count; index++)
		{
			ApplyOnce(services, _groups[index], key);
		}
	}

	/// <summary>Asks the removable groups that were applied to remove themselves: the groups of the container, and the groups of the credential domain of a builder.</summary>
	/// <param name="builder">The builder that asked; it is given to each remover, so a remover records what it does for the credential domain of the caller.</param>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>A group without a remover is left alone. A group that was never applied, for the container or for the key
	/// of <paramref name="builder"/>, is not asked: it added nothing. The latch keeps the group as applied, so a later call
	/// to <c>AddNetTiller</c> does not apply it again, and neither does a contribution of the same group.</remarks>
	internal void Remove(INetTillerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		for (int index = 0; index < _groups.Count; index++)
		{
			DefaultGroup group = _groups[index];
			if (group.Remove is { } remove && _applied.Contains((group.Name, ScopeKey(group, builder.Name))))
			{
				remove(builder);
			}
		}
	}

	// The one way a group enters the set, for the groups a set is seeded with and for the groups that are contributed: checked, and refused when another group has its name.
	private void Admit(DefaultGroup? group, string parameterName)
	{
		Check(group, parameterName);

		string name = group.Name;
		if (_groups.Exists(existing => string.Equals(existing.Name, name, StringComparison.Ordinal)))
		{
			throw new ArgumentException(DUPLICATE_NAME_MESSAGE, parameterName);
		}

		_groups.Add(group);
	}

	// A group is marked as applied before it runs, so that one that throws is not applied a second time.
	private void ApplyOnce(IServiceCollection services, DefaultGroup group, string? key)
	{
		string? scopeKey = ScopeKey(group, key);
		if (_applied.Add((group.Name, scopeKey)))
		{
			group.Apply(new NetTillerBuilder(services, scopeKey));
		}
	}

	// A group of the container is applied for the whole collection, which the key null stands for; a group of a credential domain is applied for the key of the domain.
	private static string? ScopeKey(DefaultGroup group, string? key) => group.Scope == FeatureScope.Container ? null : key;
}
