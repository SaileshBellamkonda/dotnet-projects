// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The start-up check that a package uses to say which feature it needs.
/// </summary>
/// <remarks>
/// <para>
/// A static class because the check is an extension method on <see cref="INetTillerBuilder"/>. It is a validation helper and not a feature verb: it registers nothing for the feature and records nothing in the
/// history, it only states a requirement. A satellite package that works on top of another package (the steps of a workflow engine that need a session protocol, for example) states what it needs when the host adds it,
/// and a host that left the feature out learns it when the options of NetTiller are validated.
/// </para>
/// </remarks>
public static class FeatureRequirementExtensions
{
	/// <summary>States that a feature has to be in force in the credential domain of the builder.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="seam">The id of the seam, see <see cref="FeatureSeams"/>.</param>
	/// <param name="key">The key of the item the package needs, for example a protocol name.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="seam"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="seam"/> or <paramref name="key"/> is not a valid name.</exception>
	/// <remarks>
	/// <para>
	/// <b>When it is checked.</b> The requirement is checked when the options of NetTiller are validated, not when this method is called, so the order of the calls does not matter: the feature may be selected before or
	/// after the requirement is stated. This method also switches on validation at the start of the host (<c>ValidateOnStart</c>) for the options of the credential domain of the builder, whichever <c>AddNetTiller</c>
	/// overload created it, so a host that runs the start-up validation (the Generic Host does) fails to start with an <see cref="OptionsValidationException"/> while the feature is missing. Switching it on validates all
	/// of the options of that credential domain at start, not only the requirement. A host that does not run the start-up validation fails at the first use of the client instead. The options of every credential domain
	/// report every unmet requirement of the container.
	/// </para>
	/// <para>
	/// <b>Which feature satisfies it.</b> A feature in force in the <see cref="FeatureCatalog"/> with the same seam and key, compared ignoring case: a container feature satisfies the requirement of any
	/// credential domain, a domain feature only the requirement of its own domain. The same requirement stated twice is reported once.
	/// </para>
	/// <para>
	/// <b>The message.</b> The failure is fixed text. The only variables in it are the seam and the key, which passed the name grammar when the requirement was stated, so nothing that came from a device or from a user
	/// appears.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder RequireFeature(this INetTillerBuilder builder, string seam, string key)
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureNames.Require(seam, nameof(seam));
		FeatureNames.Require(key, nameof(key));

		FeatureLog.ForWriting(builder.Services).Add(new FeatureRequirement(seam, key, builder.Name));
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<NetTillerOptions>, FeatureRequirementValidator>());
		_ = (builder.Name is null ? builder.Services.AddOptions<NetTillerOptions>() : builder.Services.AddOptions<NetTillerOptions>(builder.Name)).ValidateOnStart();
		return builder;
	}
}
