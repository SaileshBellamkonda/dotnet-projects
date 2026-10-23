// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The reference verbs of a package outside NetTiller: <c>Use</c>, <c>Add</c>, <c>Remove</c> and <c>Update</c> written on the root builder and on two scope builders, each with a constant owner and the meaning of its name.
/// </summary>
/// <remarks>
/// <para>
/// A package author copies this shape. Every verb checks its arguments, hands the work to one primitive with the owner first (<see cref="AcmeSeam"/>), and returns the builder it was called on, so a chain keeps its type. The
/// primitive registers what the item owns and records what happened; <see cref="AcmeSeam"/> says what each verb reports.
/// </para>
/// <para>
/// The session protocol is an exclusive seam with one selection for each credential domain; the lease coordinator is an exclusive seam of the container; the policies are a collection of the container and the transcript sinks
/// a collection for each credential domain. The owner is the full name of this assembly, as it is for every package.
/// </para>
/// </remarks>
internal static class AcmeSeamVerbs
{
	/// <summary>Selects the session protocol of the credential domain of the builder, replacing the one selected before.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="protocol">The key of the protocol.</param>
	/// <returns>The same builder.</returns>
	internal static INetTillerBuilder UseAcmeSessionProtocol(this INetTillerBuilder builder, string protocol)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(protocol);

		AcmeSeam.Select(builder, AcmeFeatureVerbs.OWNER, FeatureSeams.SESSION_PROTOCOL, FeatureScope.Domain, protocol);
		return builder;
	}

	/// <summary>Changes the options of the session protocol that is selected in the credential domain of the builder.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="protocol">The key of the protocol.</param>
	/// <returns>The same builder.</returns>
	internal static INetTillerBuilder UpdateAcmeSessionProtocol(this INetTillerBuilder builder, string protocol)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(protocol);

		AcmeSeam.Update(builder, AcmeFeatureVerbs.OWNER, FeatureSeams.SESSION_PROTOCOL, FeatureScope.Domain, protocol);
		return builder;
	}

	/// <summary>Selects the lease coordinator of the container, replacing the one selected before.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="coordinator">The key of the coordinator.</param>
	/// <returns>The same builder.</returns>
	internal static INetTillerBuilder UseAcmeLeaseCoordinator(this INetTillerBuilder builder, string coordinator)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(coordinator);

		AcmeSeam.Select(builder, AcmeFeatureVerbs.OWNER, FeatureSeams.LEASE_COORDINATOR, FeatureScope.Container, coordinator);
		return builder;
	}

	/// <summary>Adds a governance policy to the container.</summary>
	/// <param name="scope">The governance scope builder.</param>
	/// <param name="policy">The key of the policy.</param>
	/// <returns>The same scope builder.</returns>
	internal static IGovernanceBuilder AddAcmePolicy(this IGovernanceBuilder scope, string policy)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(policy);

		AcmeSeam.Add(scope, AcmeFeatureVerbs.OWNER, FeatureSeams.GOVERNANCE, FeatureScope.Container, policy);
		return scope;
	}

	/// <summary>Removes a governance policy from the container.</summary>
	/// <param name="scope">The governance scope builder.</param>
	/// <param name="policy">The key of the policy.</param>
	/// <returns>The same scope builder.</returns>
	internal static IGovernanceBuilder RemoveAcmePolicy(this IGovernanceBuilder scope, string policy)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(policy);

		AcmeSeam.Remove(scope, AcmeFeatureVerbs.OWNER, FeatureSeams.GOVERNANCE, FeatureScope.Container, policy);
		return scope;
	}

	/// <summary>Changes a governance policy of the container in place.</summary>
	/// <param name="scope">The governance scope builder.</param>
	/// <param name="policy">The key of the policy.</param>
	/// <returns>The same scope builder.</returns>
	internal static IGovernanceBuilder UpdateAcmePolicy(this IGovernanceBuilder scope, string policy)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(policy);

		AcmeSeam.Update(scope, AcmeFeatureVerbs.OWNER, FeatureSeams.GOVERNANCE, FeatureScope.Container, policy);
		return scope;
	}

	/// <summary>Adds a transcript sink to the credential domain of the builder.</summary>
	/// <param name="scope">The observability scope builder.</param>
	/// <param name="sink">The key of the sink.</param>
	/// <returns>The same scope builder.</returns>
	internal static IObservabilityBuilder AddAcmeTranscriptSink(this IObservabilityBuilder scope, string sink)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(sink);

		AcmeSeam.Add(scope, AcmeFeatureVerbs.OWNER, FeatureSeams.TRANSCRIPT_SINK, FeatureScope.Domain, sink);
		return scope;
	}

	/// <summary>Removes a transcript sink from the credential domain of the builder.</summary>
	/// <param name="scope">The observability scope builder.</param>
	/// <param name="sink">The key of the sink.</param>
	/// <returns>The same scope builder.</returns>
	internal static IObservabilityBuilder RemoveAcmeTranscriptSink(this IObservabilityBuilder scope, string sink)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(sink);

		AcmeSeam.Remove(scope, AcmeFeatureVerbs.OWNER, FeatureSeams.TRANSCRIPT_SINK, FeatureScope.Domain, sink);
		return scope;
	}

	/// <summary>Changes a transcript sink of the credential domain of the builder in place.</summary>
	/// <param name="scope">The observability scope builder.</param>
	/// <param name="sink">The key of the sink.</param>
	/// <returns>The same scope builder.</returns>
	internal static IObservabilityBuilder UpdateAcmeTranscriptSink(this IObservabilityBuilder scope, string sink)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(sink);

		AcmeSeam.Update(scope, AcmeFeatureVerbs.OWNER, FeatureSeams.TRANSCRIPT_SINK, FeatureScope.Domain, sink);
		return scope;
	}
}
