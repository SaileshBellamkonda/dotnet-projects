// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The openers of the scope builders: each runs a callback against the scope builder of an area, so that the verbs of the area stay together in one place.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="INetTillerBuilder"/>. An opener only opens a scope: it records nothing and registers nothing, and the callback runs at once. The verbs that
/// supply items to the area are extension methods on the scope interface, defined by the packages that supply them, so a package never references the package that owns the area.
/// </para>
/// </remarks>
public static class FeatureScopeExtensions
{
	/// <summary>Opens the scope of the audit sinks, approval hooks, command policies and operation filters and runs a callback against it.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="configure">A callback that receives the scope builder; the verbs that supply the audit sinks, approval hooks, command policies and operation filters are extension methods on it.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The callback runs before this method returns, with a scope builder over the same service collection and the same service key as <paramref name="builder"/>. Opening a scope records nothing; the verbs
	/// that the callback calls record themselves. An exception from the callback reaches the caller unchanged, and what the callback registered before it threw stays registered.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder ConfigureGovernance(this INetTillerBuilder builder, Action<IGovernanceBuilder> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		configure(new GovernanceBuilder(builder.Services, builder.Name));
		return builder;
	}

	/// <summary>Opens the scope of the volatile-line, secret-line and redaction rules and runs a callback against it.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="configure">A callback that receives the scope builder; the verbs that supply the volatile-line, secret-line and redaction rules are extension methods on it.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The callback runs before this method returns, with a scope builder over the same service collection and the same service key as <paramref name="builder"/>. Opening a scope records nothing; the verbs
	/// that the callback calls record themselves. An exception from the callback reaches the caller unchanged, and what the callback registered before it threw stays registered.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder ConfigureConfigRules(this INetTillerBuilder builder, Action<IConfigRulesBuilder> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		configure(new ConfigRulesBuilder(builder.Services, builder.Name));
		return builder;
	}

	/// <summary>Opens the scope of the sources of device state and of the device inventory and runs a callback against it.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="configure">A callback that receives the scope builder; the verbs that supply the sources of device state and of the device inventory are extension methods on it.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The callback runs before this method returns, with a scope builder over the same service collection and the same service key as <paramref name="builder"/>. Opening a scope records nothing; the verbs
	/// that the callback calls record themselves. An exception from the callback reaches the caller unchanged, and what the callback registered before it threw stays registered.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder ConfigureState(this INetTillerBuilder builder, Action<IStateBuilder> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		configure(new StateBuilder(builder.Services, builder.Name));
		return builder;
	}

	/// <summary>Opens the scope of the transcript sinks and the health checks and runs a callback against it.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="configure">A callback that receives the scope builder; the verbs that supply the transcript sinks and the health checks are extension methods on it.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The callback runs before this method returns, with a scope builder over the same service collection and the same service key as <paramref name="builder"/>. Opening a scope records nothing; the verbs
	/// that the callback calls record themselves. An exception from the callback reaches the caller unchanged, and what the callback registered before it threw stays registered.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder ConfigureObservability(this INetTillerBuilder builder, Action<IObservabilityBuilder> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		configure(new ObservabilityBuilder(builder.Services, builder.Name));
		return builder;
	}

	/// <summary>Opens the scope of the management capabilities and the capability providers and runs a callback against it.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="configure">A callback that receives the scope builder; the verbs that supply the management capabilities and the capability providers are extension methods on it.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The callback runs before this method returns, with a scope builder over the same service collection and the same service key as <paramref name="builder"/>. Opening a scope records nothing; the verbs
	/// that the callback calls record themselves. An exception from the callback reaches the caller unchanged, and what the callback registered before it threw stays registered.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder ConfigureCapabilities(this INetTillerBuilder builder, Action<ICapabilitiesBuilder> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		configure(new CapabilitiesBuilder(builder.Services, builder.Name));
		return builder;
	}

	/// <summary>Opens the scope of the transport decorators and runs a callback against it.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="configure">A callback that receives the scope builder; the verbs that supply the transport decorators are extension methods on it.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The callback runs before this method returns, with a scope builder over the same service collection and the same service key as <paramref name="builder"/>. Opening a scope records nothing; the verbs
	/// that the callback calls record themselves. An exception from the callback reaches the caller unchanged, and what the callback registered before it threw stays registered.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder ConfigureDecorators(this INetTillerBuilder builder, Action<IDecoratorsBuilder> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		configure(new DecoratorsBuilder(builder.Services, builder.Name));
		return builder;
	}
}
