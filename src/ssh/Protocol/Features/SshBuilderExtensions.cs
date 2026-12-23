// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// Opens the scopes of a builder and states what a feature needs.
/// </summary>
/// <remarks>
/// <para>
/// An opener records and registers nothing. It runs the callback before it returns, on a scope of the same builder.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshBuilderExtensions
{
	/// <summary>Sets up algorithms and key types.</summary>
	/// <typeparam name="TBuilder">The kind of builder.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="configure">The calls on the scope.</param>
	/// <returns><paramref name="builder"/>.</returns>
	public static TBuilder ConfigureAlgorithms<TBuilder>(this TBuilder builder, Action<ISshAlgorithmsBuilder> configure)
		where TBuilder : ISshFeatureBuilder
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);
		configure(new SshBuilder(builder.Services, builder.Name, builder.Role));

		return builder;
	}

	/// <summary>Sets up limits and carriers.</summary>
	/// <typeparam name="TBuilder">The kind of builder.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="configure">The calls on the scope.</param>
	/// <returns><paramref name="builder"/>.</returns>
	public static TBuilder ConfigureTransport<TBuilder>(this TBuilder builder, Action<ISshTransportBuilder> configure)
		where TBuilder : ISshFeatureBuilder
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);
		configure(new SshBuilder(builder.Services, builder.Name, builder.Role));

		return builder;
	}

	/// <summary>Sets up host and user authentication.</summary>
	/// <typeparam name="TBuilder">The kind of builder.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="configure">The calls on the scope.</param>
	/// <returns><paramref name="builder"/>.</returns>
	public static TBuilder ConfigureAuthentication<TBuilder>(this TBuilder builder, Action<ISshAuthenticationBuilder> configure)
		where TBuilder : ISshFeatureBuilder
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);
		configure(new SshBuilder(builder.Services, builder.Name, builder.Role));

		return builder;
	}

	/// <summary>Sets up audit and policy.</summary>
	/// <typeparam name="TBuilder">The kind of builder.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="configure">The calls on the scope.</param>
	/// <returns><paramref name="builder"/>.</returns>
	public static TBuilder ConfigureGovernance<TBuilder>(this TBuilder builder, Action<ISshGovernanceBuilder> configure)
		where TBuilder : ISshFeatureBuilder
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);
		configure(new SshBuilder(builder.Services, builder.Name, builder.Role));

		return builder;
	}

	/// <summary>Sets up recording and telemetry.</summary>
	/// <typeparam name="TBuilder">The kind of builder.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="configure">The calls on the scope.</param>
	/// <returns><paramref name="builder"/>.</returns>
	public static TBuilder ConfigureObservability<TBuilder>(this TBuilder builder, Action<ISshObservabilityBuilder> configure)
		where TBuilder : ISshFeatureBuilder
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);
		configure(new SshBuilder(builder.Services, builder.Name, builder.Role));

		return builder;
	}

	/// <summary>Sets up channel types, requests and subsystems.</summary>
	/// <typeparam name="TBuilder">The kind of builder.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="configure">The calls on the scope.</param>
	/// <returns><paramref name="builder"/>.</returns>
	public static TBuilder ConfigureChannels<TBuilder>(this TBuilder builder, Action<ISshChannelsBuilder> configure)
		where TBuilder : ISshFeatureBuilder
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);
		configure(new SshBuilder(builder.Services, builder.Name, builder.Role));

		return builder;
	}

	/// <summary>Sets up forwarding.</summary>
	/// <typeparam name="TBuilder">The kind of builder.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="configure">The calls on the scope.</param>
	/// <returns><paramref name="builder"/>.</returns>
	public static TBuilder ConfigureForwarding<TBuilder>(this TBuilder builder, Action<ISshForwardingBuilder> configure)
		where TBuilder : ISshFeatureBuilder
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);
		configure(new SshBuilder(builder.Services, builder.Name, builder.Role));

		return builder;
	}

	/// <summary>States that a feature must be in force when the host starts.</summary>
	/// <typeparam name="TBuilder">The kind of builder.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="seam">The seam of the feature.</param>
	/// <param name="key">The key of the feature.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <remarks>
	/// <para>
	/// It is checked at start, so the order of the calls does not matter.
	/// </para>
	/// </remarks>
	public static TBuilder RequireFeature<TBuilder>(this TBuilder builder, string seam, string key)
		where TBuilder : ISshFeatureBuilder
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(seam);
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		SshFeatureSetup.ForWriting(builder.Services).Log.Require(seam, key, builder.Name, SshFeatureRoles.Of(builder, seam));

		return builder;
	}
}
