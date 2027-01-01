// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The one place where the verbs of the sample write to the feature log: it keeps a verb idempotent and records what the verb did, with the owner of the sample. A claim also states the contract the sample was built for; a
/// verb that claims nothing states it itself.
/// </summary>
/// <remarks>
/// <para>
/// The feature log is written with the two public helpers <see cref="FeatureRecording.RecordFeature{TBuilder}"/> and <see cref="FeatureRecording.RecordFinding{TBuilder}"/>; a package cannot read the log while it
/// registers, so a verb that must change nothing when it is called again keeps its own evidence in the service collection: a small marker singleton that names the item (the seam, the key, the scope and, for an item of a credential
/// domain, the domain). A verb claims its item first, and registers and records only when the claim is new.
/// </para>
/// </remarks>
internal static class SampleFeatures
{
	private const string APPLIES_TO_EVERY_DOMAIN = "The call belongs to the whole container, so it applies to every credential domain, not only to the one of this builder.";

	/// <summary>
	/// Claims an item for the sample. When the claim is new, the registrations are added to the service collection and the item is recorded as added; a container item that is claimed from the builder of a credential domain also
	/// records information that the call applies to every domain. When the same item was claimed before, nothing is registered and nothing is recorded.
	/// </summary>
	/// <param name="builder">The builder the verb was called on, the root builder or a scope builder.</param>
	/// <param name="seam">The id of the seam, see <see cref="FeatureSeams"/>.</param>
	/// <param name="key">The key of the item.</param>
	/// <param name="scope">Whether the item belongs to the credential domain of the builder or to the whole container.</param>
	/// <param name="registrations">The service registrations of the item, added only when the claim is new.</param>
	/// <returns><see langword="true"/> when the claim is new; <see langword="false"/> when the item was claimed before and nothing changed.</returns>
	internal static bool TryClaim(IFeatureBuilder builder, string seam, string key, FeatureScope scope, params ReadOnlySpan<ServiceDescriptor> registrations)
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureOperations.RequireContract(builder, SampleNames.OWNER, SampleNames.BUILT_FOR_CONTRACT);

		ClaimedItem item = new(seam, key, scope, scope == FeatureScope.Container ? null : builder.Name);
		foreach (ServiceDescriptor descriptor in builder.Services)
		{
			if (descriptor.ServiceType == typeof(ClaimedItem) && item.Equals(descriptor.ImplementationInstance))
			{
				return false;
			}
		}

		builder.Services.AddSingleton(item);
		foreach (ServiceDescriptor registration in registrations)
		{
			builder.Services.Add(registration);
		}

		_ = builder.RecordFeature(seam, key, FeatureAction.Added, scope, SampleNames.OWNER);
		if (scope == FeatureScope.Container && builder.Name is not null)
		{
			_ = builder.RecordFinding(seam, key, FeatureSeverity.Information, APPLIES_TO_EVERY_DOMAIN, SampleNames.OWNER);
		}

		return true;
	}

	/// <summary>The marker that a verb of the sample has claimed an item in a service collection.</summary>
	/// <param name="Seam">The id of the seam.</param>
	/// <param name="Key">The key of the item.</param>
	/// <param name="Scope">The scope of the item.</param>
	/// <param name="Domain">The service key of the credential domain for an item of a domain, <see langword="null"/> for the default domain and for an item of the whole container.</param>
	private sealed record ClaimedItem(string Seam, string Key, FeatureScope Scope, string? Domain);
}
