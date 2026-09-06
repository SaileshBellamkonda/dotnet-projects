// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The helpers that a verb calls to record what it did and to read what is in force, so that the <see cref="FeatureCatalog"/> shows it.
/// </summary>
/// <remarks>
/// <para>
/// A static class because the writes are extension methods on <see cref="IFeatureBuilder"/>: they work on the root builder and on every scope builder, and on a builder that a package implements itself. They are
/// generic over the builder so that they return the type they were called on and a verb keeps its chain. A verb that claims an item of a seam (it selects the implementation of an exclusive seam, or adds, removes or updates an item)
/// calls the operations of <see cref="FeatureOperations"/>, which read the log and write the record and the findings of the claim, and records nothing else itself; <see cref="RecordFeature{TBuilder}"/> and
/// <see cref="RecordFinding{TBuilder}"/> are for what the operations do not cover. Every call passes a constant owner, the full name of the assembly of the package, for example <c>GoldBull.NetTiller.Protocol.Ssh</c>; the owner is not read
/// from the assembly with reflection, so a package stays trimmable and native-AOT compatible, and a test of the package compares the constant with the name of its assembly.
/// </para>
/// <para>
/// Seam, key and owner follow the name grammar (one to 64 letters, digits, dots, hyphens or underscores). A value outside it is refused with fixed text that never repeats the value, so nothing that came from a device or
/// from a user can end up in the catalog or in a message.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// public static INetTillerBuilder UseAcmeLeases(this INetTillerBuilder builder)
/// {
///     ArgumentNullException.ThrowIfNull(builder);
///     builder.Services.RemoveAll&lt;IDeviceLeaseCoordinator&gt;();
///     builder.Services.AddSingleton&lt;IDeviceLeaseCoordinator, AcmeLeaseCoordinator&gt;();
///     FeatureOperations.Select(builder, "Contoso.NetTiller.Leases", FeatureSeams.LEASE_COORDINATOR, "acme", FeatureScope.Container);
///     return builder;
/// }
/// </code>
/// </example>
public static class FeatureRecording
{
	/// <summary>Records what a verb did to a feature.</summary>
	/// <typeparam name="TBuilder">The type of the builder, which is also the type that is returned.</typeparam>
	/// <param name="builder">The builder the verb was called on; the record carries its service key as the credential domain.</param>
	/// <param name="seam">The id of the seam, see <see cref="FeatureSeams"/>.</param>
	/// <param name="key">The key of the item in the seam.</param>
	/// <param name="action">What the verb did.</param>
	/// <param name="scope">Whether the feature belongs to the credential domain of the builder or to the whole container.</param>
	/// <param name="owner">The package that supplied the verb: a constant, the full name of its assembly.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="seam"/>, <paramref name="key"/> or <paramref name="owner"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="seam"/>, <paramref name="key"/> or <paramref name="owner"/> is not a valid name.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="action"/> or <paramref name="scope"/> is not a member of its enumeration.</exception>
	/// <remarks>
	/// <para>
	/// Nothing is registered in the service collection by this call except the feature log itself, which is found or added once for the collection, with the hook that logs the catalog when a host starts and the check that
	/// fails the start of a host while the log holds a problem. The verb registers its own services. Every call adds one record to the
	/// history, so calling it again with the same arguments adds another record; the catalog adds the records up.
	/// </para>
	/// </remarks>
	public static TBuilder RecordFeature<TBuilder>(this TBuilder builder, string seam, string key, FeatureAction action, FeatureScope scope, string owner)
		where TBuilder : IFeatureBuilder
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureNames.Require(seam, nameof(seam));
		FeatureNames.Require(key, nameof(key));
		FeatureNames.Require(owner, nameof(owner));
		ThrowIfUndefined(action, nameof(action));
		ThrowIfUndefined(scope, nameof(scope));

		FeatureLog.ForWriting(builder.Services).Add(new FeatureRecord(seam, key, action, scope, builder.Name, owner));
		return builder;
	}

	/// <summary>Records a remark about a feature.</summary>
	/// <typeparam name="TBuilder">The type of the builder, which is also the type that is returned.</typeparam>
	/// <param name="builder">The builder the verb was called on; the finding carries its service key as the credential domain.</param>
	/// <param name="seam">The id of the seam the finding is about.</param>
	/// <param name="key">The key of the item the finding is about.</param>
	/// <param name="severity">Whether the finding is information or a problem.</param>
	/// <param name="text">The fixed text of the finding; it must not repeat a value that came from a device or from a user.</param>
	/// <param name="owner">The package that records the finding: a constant, the full name of its assembly.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="seam"/>, <paramref name="key"/>, <paramref name="text"/> or <paramref name="owner"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="seam"/>, <paramref name="key"/> or <paramref name="owner"/> is not a valid name, or <paramref name="text"/> is empty or whitespace.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="severity"/> is not a member of its enumeration.</exception>
	/// <remarks>
	/// <para>
	/// A finding is kept apart from the records and never changes the features that are in force. It is listed in <see cref="FeatureCatalog.Findings"/> in the order it was recorded.
	/// </para>
	/// </remarks>
	public static TBuilder RecordFinding<TBuilder>(this TBuilder builder, string seam, string key, FeatureSeverity severity, string text, string owner)
		where TBuilder : IFeatureBuilder
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureNames.Require(seam, nameof(seam));
		FeatureNames.Require(key, nameof(key));
		FeatureNames.Require(owner, nameof(owner));
		ThrowIfUndefined(severity, nameof(severity));
		ArgumentException.ThrowIfNullOrWhiteSpace(text);

		FeatureLog.ForWriting(builder.Services).Add(new FeatureFinding(seam, key, builder.Name, severity, text, owner));
		return builder;
	}

	/// <summary>Reads the features in force on the service collection of a builder, in the order the items were first put in force.</summary>
	/// <param name="builder">The builder whose service collection is read.</param>
	/// <returns>A snapshot of the features in force at the moment of the call, so that later calls do not change it; empty when nothing was recorded.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>A plain method and not an extension method, so that it is not mistaken for a verb: the verbs are the extension methods on a builder that start with Use, Add, Remove, Update or Configure. The read does not create the log of the collection, and it changes nothing in it.</remarks>
	public static IReadOnlyList<FeatureRecord> Effective(IFeatureBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return FeatureLog.Find(builder.Services)?.Effective() ?? [];
	}

	private static void ThrowIfUndefined<TEnum>(TEnum value, string parameterName)
		where TEnum : struct, Enum
	{
		if (!Enum.IsDefined(value))
		{
			throw new ArgumentOutOfRangeException(parameterName, "The value is not a member of its enumeration.");
		}
	}
}
