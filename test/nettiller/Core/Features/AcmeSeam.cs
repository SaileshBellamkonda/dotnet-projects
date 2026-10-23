// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The primitives behind the reference verbs: what a package does for each of the four verbs, with the owner first, written with the public API only.
/// </summary>
/// <remarks>
/// <para>
/// A package registers what an item owns in the service collection, so the collection is the only state a verb has; here the item owns one <see cref="Registration"/>. A verb finds what is already there by looking at its
/// own registrations, never at the feature log, which a package cannot reach. Every verb then records what it did with <see cref="FeatureRecording.RecordFeature{TBuilder}"/> and what it has to say about the call with
/// <see cref="FeatureRecording.RecordFinding{TBuilder}"/>; the library computes no finding for a verb.
/// </para>
/// <para>
/// <b>Use</b> selects the item of an exclusive seam. It drops what the previous selection owned (the whole credential domain for a seam of the domain, the whole container for a seam of the container, the registrations of the same
/// key for an exclusive-per-key seam of the container), registers the new item and records <c>Replaced</c> when there was a previous selection and <c>Selected</c> otherwise. A replacement is information, because the last
/// call wins; selecting the item of an exclusive seam of the container from a builder other than the one that made the earlier selection is a problem, because two credential domains would then be in dispute over it.
/// </para>
/// <para>
/// <b>Add</b> registers one more item and records <c>Added</c>. Adding what the same owner added before changes nothing and records nothing; an item another owner added is a problem and the first registration stays.
/// <b>Remove</b> drops the item, whoever owns it (the owner is the actor, never a filter), and records <c>Removed</c>; an item that is not there is information. <b>Update</b> changes the item in place and records
/// <c>Updated</c>; an item that is not there is a problem, because a verb the host called must not do nothing without saying so.
/// </para>
/// <para>
/// <b>Scope.</b> Add, Remove and Update of a seam of the whole container that a keyed builder calls are information on every call ("applies to every domain"), because the effect is not limited to that domain.
/// </para>
/// </remarks>
internal static class AcmeSeam
{
	/// <summary>Selects an item of an exclusive seam, replacing the previous selection.</summary>
	/// <param name="builder">The builder the verb was called on.</param>
	/// <param name="owner">The owner: a constant, the full name of the assembly of the package.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <param name="scope">Whether the feature belongs to the credential domain of the builder or to the container.</param>
	/// <param name="key">The key of the item.</param>
	internal static void Select(IFeatureBuilder builder, string owner, string seam, FeatureScope scope, string key)
	{
		IServiceCollection services = builder.Services;
		SeamKind? kind = FeatureSeams.KindOf(seam);
		List<Registration> previous = [.. RegistrationsOf(services).Where(registration => Excludes(registration, builder, seam, scope, kind, key))];

		Drop(services, previous);
		services.AddSingleton(new Registration(seam, scope, builder.Name, key, owner, 0));

		if (previous.Count == 0)
		{
			_ = builder.RecordFeature(seam, key, FeatureAction.Selected, scope, owner);
		}
		else
		{
			_ = builder.RecordFeature(seam, key, FeatureAction.Replaced, scope, owner);

			if (scope == FeatureScope.Container && previous.Exists(registration => !string.Equals(registration.Domain, builder.Name, StringComparison.Ordinal)))
			{
				_ = builder.RecordFinding(seam, key, FeatureSeverity.Problem, "The selection of the container was made from two different builders.", owner);
			}
			else
			{
				_ = builder.RecordFinding(seam, key, FeatureSeverity.Information, "The previous selection was replaced.", owner);
			}
		}
	}

	/// <summary>Adds one more item.</summary>
	/// <param name="builder">The builder the verb was called on.</param>
	/// <param name="owner">The owner: a constant, the full name of the assembly of the package.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <param name="scope">Whether the feature belongs to the credential domain of the builder or to the container.</param>
	/// <param name="key">The key of the item.</param>
	internal static void Add(IFeatureBuilder builder, string owner, string seam, FeatureScope scope, string key)
	{
		SayItAppliesToEveryDomain(builder, owner, seam, scope, key);

		Registration? existing = Find(builder, seam, scope, key);
		if (existing is not null)
		{
			if (!string.Equals(existing.Owner, owner, StringComparison.Ordinal))
			{
				_ = builder.RecordFinding(seam, key, FeatureSeverity.Problem, "The item was added by another package.", owner);
			}

			return;
		}

		builder.Services.AddSingleton(new Registration(seam, scope, builder.Name, key, owner, 0));
		_ = builder.RecordFeature(seam, key, FeatureAction.Added, scope, owner);
	}

	/// <summary>Removes an item, whoever owns it.</summary>
	/// <param name="builder">The builder the verb was called on.</param>
	/// <param name="owner">The actor: a constant, the full name of the assembly of the package.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <param name="scope">Whether the feature belongs to the credential domain of the builder or to the container.</param>
	/// <param name="key">The key of the item.</param>
	internal static void Remove(IFeatureBuilder builder, string owner, string seam, FeatureScope scope, string key)
	{
		SayItAppliesToEveryDomain(builder, owner, seam, scope, key);

		Registration? existing = Find(builder, seam, scope, key);
		if (existing is null)
		{
			_ = builder.RecordFinding(seam, key, FeatureSeverity.Information, "There was nothing to remove.", owner);
			return;
		}

		Drop(builder.Services, [existing]);
		_ = builder.RecordFeature(seam, key, FeatureAction.Removed, scope, owner);
	}

	/// <summary>Changes an item in place.</summary>
	/// <param name="builder">The builder the verb was called on.</param>
	/// <param name="owner">The actor: a constant, the full name of the assembly of the package.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <param name="scope">Whether the feature belongs to the credential domain of the builder or to the container.</param>
	/// <param name="key">The key of the item.</param>
	internal static void Update(IFeatureBuilder builder, string owner, string seam, FeatureScope scope, string key)
	{
		SayItAppliesToEveryDomain(builder, owner, seam, scope, key);

		Registration? existing = Find(builder, seam, scope, key);
		if (existing is null)
		{
			_ = builder.RecordFinding(seam, key, FeatureSeverity.Problem, "There was nothing to update.", owner);
			return;
		}

		Drop(builder.Services, [existing]);
		builder.Services.AddSingleton(existing with { Revision = existing.Revision + 1 });
		_ = builder.RecordFeature(seam, key, FeatureAction.Updated, scope, owner);
	}

	/// <summary>Counts the registrations that an item owns.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <param name="scope">Whether the feature belongs to a credential domain or to the container.</param>
	/// <param name="key">The key of the item.</param>
	/// <param name="domain">The service key of the credential domain; the container ignores it.</param>
	/// <returns>The number of registrations of the item, which is zero for an item that is not there or was dropped.</returns>
	internal static int CountOwned(IServiceCollection services, string seam, FeatureScope scope, string key, string? domain) =>
		RegistrationsOf(services).Count(registration =>
			Same(registration.Seam, seam)
			&& Same(registration.Key, key)
			&& registration.Scope == scope
			&& (scope == FeatureScope.Container || string.Equals(registration.Domain, domain, StringComparison.Ordinal)));

	/// <summary>Tells whether the service collection holds what an item owns.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <param name="scope">Whether the feature belongs to a credential domain or to the container.</param>
	/// <param name="key">The key of the item.</param>
	/// <param name="domain">The service key of the credential domain; the container ignores it.</param>
	/// <returns><see langword="true"/> while the item owns a registration.</returns>
	internal static bool Owns(IServiceCollection services, string seam, FeatureScope scope, string key, string? domain) => CountOwned(services, seam, scope, key, domain) > 0;

	private static void SayItAppliesToEveryDomain(IFeatureBuilder builder, string owner, string seam, FeatureScope scope, string key)
	{
		if (scope == FeatureScope.Container && builder.Name is not null)
		{
			_ = builder.RecordFinding(seam, key, FeatureSeverity.Information, "The call applies to every domain.", owner);
		}
	}

	private static Registration? Find(IFeatureBuilder builder, string seam, FeatureScope scope, string key) =>
		RegistrationsOf(builder.Services).FirstOrDefault(registration => IsItem(registration, builder, seam, scope, key));

	private static List<Registration> RegistrationsOf(IServiceCollection services) =>
		[.. services.Where(static descriptor => descriptor.ServiceType == typeof(Registration)).Select(static descriptor => (Registration)descriptor.ImplementationInstance!)];

	private static void Drop(IServiceCollection services, IReadOnlyCollection<Registration> registrations)
	{
		for (int index = services.Count - 1; index >= 0; index--)
		{
			if (services[index].ServiceType == typeof(Registration) && registrations.Contains((Registration)services[index].ImplementationInstance!))
			{
				services.RemoveAt(index);
			}
		}
	}

	// An item is its seam and key (ignoring case) and its scope; an item of a credential domain is also that domain.
	private static bool IsItem(Registration registration, IFeatureBuilder builder, string seam, FeatureScope scope, string key) =>
		Same(registration.Seam, seam)
		&& Same(registration.Key, key)
		&& registration.Scope == scope
		&& (scope == FeatureScope.Container || string.Equals(registration.Domain, builder.Name, StringComparison.Ordinal));

	// What a new selection takes out: in a credential domain, everything the domain selected; in the container, everything it selected, or only the same key on an exclusive-per-key seam.
	private static bool Excludes(Registration registration, IFeatureBuilder builder, string seam, FeatureScope scope, SeamKind? kind, string key)
	{
		if (!Same(registration.Seam, seam) || registration.Scope != scope)
		{
			return false;
		}

		return scope == FeatureScope.Domain
			? string.Equals(registration.Domain, builder.Name, StringComparison.Ordinal)
			: kind != SeamKind.ExclusivePerKey || Same(registration.Key, key);
	}

	private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

	// What an item owns: the service a real package would register for it.
	private sealed record Registration(string Seam, FeatureScope Scope, string? Domain, string Key, string Owner, int Revision);
}
