// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The operations that a verb performs on the feature log, whether it is a verb of NetTiller.Core or of a package: select the implementation of an exclusive seam, add an item, remove an item and update an item.
/// Each reads the records that are in the log, decides from them whether the call is information or a problem, and writes the record and the finding.
/// </summary>
/// <remarks>
/// <para>
/// <b>The rules.</b> A record in the log decides, not the order in which readers and writers ran. A selection that takes the place of an earlier one in the same builder is information (last wins), and so is a selection
/// that replaces one that another owner made in that builder. An exclusive selection of the whole container, made from a builder other than the one that made the earlier selection, is a problem, because the
/// container has one and only the order of the calls would decide which one it keeps. Adding a key that another owner added is a problem and changes nothing; adding what the same owner added is idempotent and writes
/// nothing. Removing what is not there is information. Updating what is not there is a problem, because a verb that the host called must not do nothing without saying so. An addition, a removal or an update that belongs to the
/// whole container and is made from the builder of a credential domain is information that it applies to every domain; a selection of the whole container writes no such finding, because the builder that made the earlier
/// selection decides it, as above. An item that a default group of NetTiller.Core put in force is the choice of the library: a selection that takes its place writes no finding, from whichever builder it is made.
/// </para>
/// <para>
/// <b>Owners.</b> The owner is the constant that the verb passes, the full name of the assembly of the package that defines it, so a verb that wraps the verb of another package is recorded under the owner of each. A call
/// that changes nothing writes no record, and the history shows what changed. The texts of the findings are fixed: they hold no seam, key or owner, which the finding carries in fields of its own.
/// </para>
/// <para>
/// <see cref="Select"/>, <see cref="Add"/>, <see cref="Remove"/> and <see cref="Update"/> are public so that a package writes its verbs on the same operations as the verbs of NetTiller.Core, with its own owner constant and its own registrations,
/// and does not wrap a verb of the core that records the core as the owner. Such a verb also states the contract it was built for with <see cref="RequireContract"/>.
/// <see cref="LeaseStoreBuilderExtensions.UseLeaseStore{TStore}(INetTillerBuilder, string, Func{IServiceProvider, TStore})"/> records the owner it is given, so a package writes the verb of its lease store on it. A verb that has a remark of its own writes it with <see cref="FeatureRecording.RecordFinding{TBuilder}"/>, and a verb that has to know what is in force at
/// registration reads it with <see cref="FeatureRecording.Effective"/>. What only the verbs of the core use stays internal: the selection of a default group, the update of an implementation that is always there, the keys of implementation types,
/// the helpers that write a record without asking the log, and the reports.
/// Callbacks are not rolled back and nothing here is thread-safe, because the registration of features is configuration-time work on one thread.
/// </para>
/// </remarks>
public static class FeatureOperations
{
	/// <summary>The finding of an exclusive container selection that was made from two builders.</summary>
	internal const string SELECTED_FROM_TWO_BUILDERS = "The selection belongs to the whole container, but it was made from two different builders, so the later one replaced the earlier one. Make the selection from one builder only.";

	/// <summary>The finding of a selection that replaced a selection of the same builder.</summary>
	internal const string SELECTION_REPLACED = "The selection replaced an earlier selection of the same builder.";

	/// <summary>The finding of a selection that replaced a selection that another owner made in the same builder.</summary>
	internal const string SELECTION_REPLACED_OF_ANOTHER_OWNER = "The selection replaced an earlier selection of the same builder that another package made.";

	/// <summary>The finding of an item that another owner had added.</summary>
	internal const string ADDED_BY_ANOTHER_OWNER = "The item was added before by another package, so this call changed nothing. Add it from one package only.";

	/// <summary>The finding of a removal of something that was not there.</summary>
	internal const string NOTHING_TO_REMOVE = "There was nothing to remove.";

	/// <summary>The finding of an update of something that was not there.</summary>
	internal const string NOTHING_TO_UPDATE = "There was nothing to update, so this call changed nothing.";

	/// <summary>The finding of a call of the whole container that a keyed builder made.</summary>
	internal const string APPLIES_TO_EVERY_DOMAIN = "The call belongs to the whole container, so it applies to every credential domain, not only to the one of this builder.";

	// The seam of the finding of the contract guard. It is no seam of FeatureSeams: nothing is selected or added on it.
	private const string CONTRACT_SEAM = "contract";

	/// <summary>Selects the implementation of an exclusive seam, replacing the previous selection.</summary>
	/// <param name="builder">The builder the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <param name="key">The key of the implementation.</param>
	/// <param name="scope">Whether the selection belongs to the credential domain of the builder or to the whole container.</param>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is not a valid name.</exception>
	/// <remarks>The record is Replaced when it takes the place of an item that is in force, and Selected otherwise. See <see cref="FeatureOperations"/> for the findings.</remarks>
	public static void Select(IFeatureBuilder builder, string owner, string seam, string key, FeatureScope scope)
	{
		Check(builder, owner, seam, key);

		FeatureLog log = FeatureLog.For(builder.Services);
		FeatureRecord selection = new(seam, key, FeatureAction.Selected, scope, builder.Name, owner);
		IReadOnlyList<FeatureRecord> superseded = log.Superseded(selection);
		IReadOnlyList<FeatureRecord> selected = log.SupersededExceptDefaults(selection);
		_ = builder.RecordFeature(seam, key, superseded.Count == 0 ? FeatureAction.Selected : FeatureAction.Replaced, scope, owner);
		if (selected.Count == 0)
		{
			return;
		}

		if (scope == FeatureScope.Container && selected.Any(item => !string.Equals(item.Domain, builder.Name, StringComparison.Ordinal)))
		{
			_ = builder.RecordFinding(seam, key, FeatureSeverity.Problem, SELECTED_FROM_TWO_BUILDERS, owner);
		}
		else if (selected.Any(item => !string.Equals(item.Owner, owner, StringComparison.Ordinal)))
		{
			_ = builder.RecordFinding(seam, key, FeatureSeverity.Information, SELECTION_REPLACED_OF_ANOTHER_OWNER, owner);
		}
		else
		{
			_ = builder.RecordFinding(seam, key, FeatureSeverity.Information, SELECTION_REPLACED, owner);
		}
	}

	/// <summary>Puts the implementation of an exclusive seam in force as the choice of a default group, which is the choice of the library and not the selection of a builder.</summary>
	/// <param name="builder">The builder the group is applied through; a group of the whole container is given a builder without a name.</param>
	/// <param name="owner">The package that supplies the group: a constant, the full name of its assembly.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <param name="key">The key of the implementation.</param>
	/// <param name="scope">Whether the default belongs to the credential domain of the builder or to the whole container.</param>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is not a valid name.</exception>
	/// <remarks>
	/// <para>
	/// The record is Selected, or Replaced when it takes the place of an item that is in force, and it is marked as a default of the library. It writes no finding. The mark is what makes a default different
	/// from a selection: a selection of the same seam that comes later takes its place without a finding, and it is not a selection of another builder, so a keyed builder that selects after the defaults were applied through the builder
	/// without a name is no conflict. The first <c>AddNetTiller</c> of a collection applies the default groups before it hands out a builder, so every selection of a host comes after them.
	/// </para>
	/// </remarks>
	internal static void SelectDefault(IFeatureBuilder builder, string owner, string seam, string key, FeatureScope scope)
	{
		Check(builder, owner, seam, key);

		FeatureLog log = FeatureLog.ForWriting(builder.Services);
		FeatureRecord selection = new(seam, key, FeatureAction.Selected, scope, builder.Name, owner);
		log.AddDefault(selection with { Action = log.Superseded(selection).Count == 0 ? FeatureAction.Selected : FeatureAction.Replaced });
	}

	/// <summary>Adds an item to a seam that holds several.</summary>
	/// <param name="builder">The builder the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <param name="key">The key of the item.</param>
	/// <param name="scope">Whether the item belongs to the credential domain of the builder or to the whole container.</param>
	/// <returns><see langword="true"/> when the item was added; <see langword="false"/> when it was there already, which is a problem when another owner added it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is not a valid name.</exception>
	/// <remarks>See <see cref="FeatureOperations"/> for the findings.</remarks>
	public static bool Add(IFeatureBuilder builder, string owner, string seam, string key, FeatureScope scope)
	{
		Check(builder, owner, seam, key);

		FeatureLog log = FeatureLog.For(builder.Services);
		if (log.InForce(seam, key, scope, builder.Name) is { } existing)
		{
			if (!string.Equals(existing.Owner, owner, StringComparison.Ordinal))
			{
				_ = builder.RecordFinding(seam, key, FeatureSeverity.Problem, ADDED_BY_ANOTHER_OWNER, owner);
			}

			return false;
		}

		_ = builder.RecordFeature(seam, key, FeatureAction.Added, scope, owner);
		SayItAppliesToEveryDomain(builder, owner, seam, key, scope);
		return true;
	}

	/// <summary>Removes an item.</summary>
	/// <param name="builder">The builder the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly; it is the actor that is recorded and never a filter.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <param name="key">The key of the item.</param>
	/// <param name="scope">Whether the item belongs to the credential domain of the builder or to the whole container.</param>
	/// <returns><see langword="true"/> when the item was in force and was removed; <see langword="false"/> when it was not there, which is information.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is not a valid name.</exception>
	/// <remarks>See <see cref="FeatureOperations"/> for the findings.</remarks>
	public static bool Remove(IFeatureBuilder builder, string owner, string seam, string key, FeatureScope scope)
	{
		Check(builder, owner, seam, key);

		SayItAppliesToEveryDomain(builder, owner, seam, key, scope);
		if (FeatureLog.For(builder.Services).InForce(seam, key, scope, builder.Name) is null)
		{
			_ = builder.RecordFinding(seam, key, FeatureSeverity.Information, NOTHING_TO_REMOVE, owner);
			return false;
		}

		_ = builder.RecordFeature(seam, key, FeatureAction.Removed, scope, owner);
		return true;
	}

	/// <summary>Changes an item that is in force, in place.</summary>
	/// <param name="builder">The builder the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly; it is the actor that is recorded and never a filter.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <param name="key">The key of the item.</param>
	/// <param name="scope">Whether the item belongs to the credential domain of the builder or to the whole container.</param>
	/// <returns><see langword="true"/> when the item was in force and the update was recorded; <see langword="false"/> when it was not there, which is a problem.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is not a valid name.</exception>
	/// <remarks>See <see cref="FeatureOperations"/> for the findings.</remarks>
	public static bool Update(IFeatureBuilder builder, string owner, string seam, string key, FeatureScope scope)
	{
		Check(builder, owner, seam, key);

		SayItAppliesToEveryDomain(builder, owner, seam, key, scope);
		if (FeatureLog.For(builder.Services).InForce(seam, key, scope, builder.Name) is null)
		{
			_ = builder.RecordFinding(seam, key, FeatureSeverity.Problem, NOTHING_TO_UPDATE, owner);
			return false;
		}

		_ = builder.RecordFeature(seam, key, FeatureAction.Updated, scope, owner);
		return true;
	}

	/// <summary>Changes the options of an implementation that is always there, because the library supplies it and no record puts it in force.</summary>
	/// <param name="builder">The builder the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly; it is the actor that is recorded and never a filter.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <param name="key">The key of the built-in implementation.</param>
	/// <param name="scope">Whether the options belong to the credential domain of the builder or to the whole container.</param>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is not a valid name.</exception>
	/// <remarks>The update is recorded and is never a problem, because the item is there whatever the log holds; as every
	/// update, it leaves the effective view as it is. A call that belongs to the whole container and is made from the
	/// builder of a credential domain is information that it applies to every domain.</remarks>
	internal static void UpdateBuiltIn(IFeatureBuilder builder, string owner, string seam, string key, FeatureScope scope)
	{
		Check(builder, owner, seam, key);

		SayItAppliesToEveryDomain(builder, owner, seam, key, scope);
		_ = builder.RecordFeature(seam, key, FeatureAction.Updated, scope, owner);
	}

	/// <summary>Records that an item was added, for a seam whose items are held outside the log, where the caller has decided that the item was not there.</summary>
	/// <param name="builder">The builder the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <param name="key">The key of the item.</param>
	/// <param name="scope">Whether the item belongs to the credential domain of the builder or to the whole container.</param>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is not a valid name.</exception>
	/// <remarks>The drivers and the data attached to them are held in the driver model, which knows the built-in drivers that no record put in force, so the model decides whether an item is there and this method writes what <see cref="Add"/> writes for an item that was not.</remarks>
	internal static void RecordAdded(IFeatureBuilder builder, string owner, string seam, string key, FeatureScope scope)
	{
		Check(builder, owner, seam, key);

		_ = builder.RecordFeature(seam, key, FeatureAction.Added, scope, owner);
		SayItAppliesToEveryDomain(builder, owner, seam, key, scope);
	}

	/// <summary>Records that an item was removed, where the caller has decided that the item was there.</summary>
	/// <param name="builder">The builder the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly; it is the actor that is recorded and never a filter.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <param name="key">The key of the item.</param>
	/// <param name="scope">Whether the item belongs to the credential domain of the builder or to the whole container.</param>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is not a valid name.</exception>
	/// <remarks>The counterpart of <see cref="RecordAdded"/>: the model decides, this method writes what <see cref="Remove"/> writes for an item that was there.</remarks>
	internal static void RecordRemoved(IFeatureBuilder builder, string owner, string seam, string key, FeatureScope scope)
	{
		Check(builder, owner, seam, key);

		SayItAppliesToEveryDomain(builder, owner, seam, key, scope);
		_ = builder.RecordFeature(seam, key, FeatureAction.Removed, scope, owner);
	}

	/// <summary>Records that an item was changed, where the caller has decided that the item was there.</summary>
	/// <param name="builder">The builder the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly; it is the actor that is recorded and never a filter.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <param name="key">The key of the item.</param>
	/// <param name="scope">Whether the item belongs to the credential domain of the builder or to the whole container.</param>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is not a valid name.</exception>
	/// <remarks>The counterpart of <see cref="RecordAdded"/>: the model decides, this method writes what <see cref="Update"/> writes for an item that was there.</remarks>
	internal static void RecordUpdated(IFeatureBuilder builder, string owner, string seam, string key, FeatureScope scope)
	{
		Check(builder, owner, seam, key);

		SayItAppliesToEveryDomain(builder, owner, seam, key, scope);
		_ = builder.RecordFeature(seam, key, FeatureAction.Updated, scope, owner);
	}

	/// <summary>Reports a removal of something that was not there, where the caller has decided that it was not.</summary>
	/// <param name="builder">The builder the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <param name="key">The key of the item.</param>
	/// <param name="scope">Whether the item belongs to the credential domain of the builder or to the whole container.</param>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is not a valid name.</exception>
	/// <remarks>Information, as <see cref="Remove"/> reports it.</remarks>
	internal static void ReportNothingToRemove(IFeatureBuilder builder, string owner, string seam, string key, FeatureScope scope)
	{
		Check(builder, owner, seam, key);

		SayItAppliesToEveryDomain(builder, owner, seam, key, scope);
		_ = builder.RecordFinding(seam, key, FeatureSeverity.Information, NOTHING_TO_REMOVE, owner);
	}

	/// <summary>Reports an update of something that was not there, where the caller has decided that it was not.</summary>
	/// <param name="builder">The builder the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <param name="key">The key of the item.</param>
	/// <param name="scope">Whether the item belongs to the credential domain of the builder or to the whole container.</param>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is not a valid name.</exception>
	/// <remarks>A problem, as <see cref="Update"/> reports it.</remarks>
	internal static void ReportNothingToUpdate(IFeatureBuilder builder, string owner, string seam, string key, FeatureScope scope)
	{
		Check(builder, owner, seam, key);

		SayItAppliesToEveryDomain(builder, owner, seam, key, scope);
		_ = builder.RecordFinding(seam, key, FeatureSeverity.Problem, NOTHING_TO_UPDATE, owner);
	}

	/// <summary>Reports a problem with an item that the caller refused to change, with fixed text.</summary>
	/// <param name="builder">The builder the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <param name="key">The key of the item.</param>
	/// <param name="text">The fixed text of the problem.</param>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="owner"/>, <paramref name="seam"/>, <paramref name="key"/> or <paramref name="text"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is not a valid name, or <paramref name="text"/> is blank.</exception>
	internal static void ReportProblem(IFeatureBuilder builder, string owner, string seam, string key, string text)
	{
		Check(builder, owner, seam, key);

		_ = builder.RecordFinding(seam, key, FeatureSeverity.Problem, text, owner);
	}

	/// <summary>Reports information about an item that went with another, with fixed text.</summary>
	/// <param name="builder">The builder the verb was called on.</param>
	/// <param name="owner">The package that is named by the finding: the owner of the item that went, a constant, the full name of its assembly.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <param name="key">The key of the item.</param>
	/// <param name="text">The fixed text of the information.</param>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="owner"/>, <paramref name="seam"/>, <paramref name="key"/> or <paramref name="text"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/>, <paramref name="seam"/> or <paramref name="key"/> is not a valid name, or <paramref name="text"/> is blank.</exception>
	internal static void ReportInformation(IFeatureBuilder builder, string owner, string seam, string key, string text)
	{
		Check(builder, owner, seam, key);

		_ = builder.RecordFinding(seam, key, FeatureSeverity.Information, text, owner);
	}

	/// <summary>Gets the key under which a verb records an implementation type on a seam, which no other type shares on that seam in the same service collection.</summary>
	/// <param name="builder">The builder the verb was called on.</param>
	/// <param name="seam">The id of the seam the key is for.</param>
	/// <param name="type">The implementation type.</param>
	/// <returns>The simple name of the type as <see cref="FeatureNames.OfType(Type)"/> derives it, or that name ending in a fingerprint of the type when another type holds it already on the seam.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="seam"/> or <paramref name="type"/> is <see langword="null"/>.</exception>
	/// <remarks>The verbs that keep an item once by its type use this key for the record, so that the record and the registration agree on what the item is.</remarks>
	internal static string KeyOf(IFeatureBuilder builder, string seam, Type type)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(seam);
		ArgumentNullException.ThrowIfNull(type);

		return FeatureLog.For(builder.Services).ClaimKey(seam, FeatureNames.OfType(type), type);
	}

	/// <summary>Gets the key under which a verb records an implementation type of a kind on a seam, which no other type of that kind shares on that seam in the same service collection.</summary>
	/// <param name="builder">The builder the verb was called on.</param>
	/// <param name="seam">The id of the seam the key is for.</param>
	/// <param name="kind">The kind, written in the grammar of a name, for example <c>audit-sink</c>.</param>
	/// <param name="type">The implementation type.</param>
	/// <returns>The key that is the kind, a dot and the name of the type as <see cref="FeatureNames.OfType(Type)"/> derives it, cut to the longest length, or that key ending in a fingerprint of the type when another type holds it already on the seam.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="seam"/>, <paramref name="kind"/> or <paramref name="type"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="kind"/> is not a valid name.</exception>
	internal static string KeyOf(IFeatureBuilder builder, string seam, string kind, Type type)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(seam);
		ArgumentNullException.ThrowIfNull(type);

		return FeatureLog.For(builder.Services).ClaimKey(seam, FeatureNames.OfType(kind, type), type);
	}

	/// <summary>Reports a package that was built for another contract of NetTiller.Core than the one that is loaded, so that it fails the start of the host by name instead of failing later.</summary>
	/// <param name="builder">The builder the verb of the package was called on, the root builder or a scope builder.</param>
	/// <param name="owner">The owner of the package: the full name of the assembly that defines the verb, as for <see cref="Select"/>.</param>
	/// <param name="builtForContract">The contract the package was built for: a literal or a constant of the package, not <see cref="CoreContract.Current"/>, which is the value of the loaded NetTiller.Core.</param>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="owner"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a feature name (<see cref="FeatureNames.IsValidName"/>).</exception>
	/// <remarks>
	/// <para>
	/// A call with <see cref="CoreContract.Current"/> does nothing. Any other value records a problem of the features on the seam <c>contract</c> under the key and owner <paramref name="owner"/>, once for each package
	/// however many of its verbs call the guard, so the validation of <see cref="NetTillerOptions"/> fails and names the package and both contracts.
	/// </para>
	/// <para>
	/// The guard covers a package built for another contract of a NetTiller.Core that has this method. A package that calls a member the loaded NetTiller.Core lacks fails with the missing-method error of the runtime, which
	/// can come before the guard runs, so the version range of the package reference stays the first guard.
	/// </para>
	/// </remarks>
	public static void RequireContract(IFeatureBuilder builder, string owner, int builtForContract)
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureNames.Require(owner, nameof(owner));

		if (builtForContract == CoreContract.Current)
		{
			return;
		}

		string text = string.Create(CultureInfo.InvariantCulture,
			$"The package '{owner}' was built for NetTiller contract {builtForContract}; the loaded NetTiller.Core is contract {CoreContract.Current}. Use a version of the package that is built for it.");
		bool reported = FeatureLog.ForWriting(builder.Services).Findings.Any(finding => finding.Seam == CONTRACT_SEAM && finding.Text == text);
		if (!reported)
		{
			_ = builder.RecordFinding(CONTRACT_SEAM, owner, FeatureSeverity.Problem, text, owner);
		}
	}

	private static void Check(IFeatureBuilder builder, string owner, string seam, string key)
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureNames.Require(owner, nameof(owner));
		FeatureNames.Require(seam, nameof(seam));
		FeatureNames.Require(key, nameof(key));
	}

	private static void SayItAppliesToEveryDomain(IFeatureBuilder builder, string owner, string seam, string key, FeatureScope scope)
	{
		if (scope == FeatureScope.Container && builder.Name is not null)
		{
			_ = builder.RecordFinding(seam, key, FeatureSeverity.Information, APPLIES_TO_EVERY_DOMAIN, owner);
		}
	}
}
