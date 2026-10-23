// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Adds NetTiller to a service collection with the defaults that make a client work and that write nothing to the feature log, so that a test of the log, the catalog or a verb sees only what the test records.
/// </summary>
/// <remarks>
/// <para>
/// The first <c>AddNetTiller</c> of a collection records its default groups (the signature detector, the in-process lease coordinator, the file transcript sink and the built-in rules), so the catalog of a plain
/// <c>AddNetTiller()</c> is never empty. A test whose subject is the log itself, the way a verb records, or the way the catalog adds records up, starts from a latch that holds the detector and the lease coordinator as plain
/// registrations, the way they were registered before they were groups: the container resolves a client, and the log is empty until the test writes to it. The tests of the groups themselves use the plain <c>AddNetTiller</c>.
/// </para>
/// <para>
/// The registrations repeat what the groups register, so <see cref="QuietDefaultsTests"/> compares the services of a collection made here with those of a plain <c>AddNetTiller()</c>: the helper cannot drift from the groups unseen. The group
/// of the fleet runner records nothing, so the helper holds it as it is, with the verbs of the group itself, and the runner is registered here as it is by a plain call.
/// </para>
/// <para>
/// The helper leaves out the groups that exist only to be recorded: the file transcript sink and the two groups of built-in configuration rules. A collection made here is in force for none of them (the file sink is a member of a composite
/// only for a domain whose log says it is in force), so a test that depends on the file sink or on the built-in rules starts from the plain <c>AddNetTiller</c>.
/// </para>
/// </remarks>
internal static class QuietDefaults
{
	private static readonly DefaultGroup[] _quiet =
	[
		new(DefaultGroups.SIGNATURE_DETECTOR, FeatureScope.Container, static builder => builder.Services.TryAddSingleton<IDeviceTypeDetector>(DetectorBuilderExtensions.CreateSignatureDetector)),
		new(DefaultGroups.IN_PROCESS_LEASES, FeatureScope.Container, static builder => builder.Services.TryAddSingleton<IDeviceLeaseCoordinator>(DefaultGroups.CreateInProcessLeases)),
		new(DefaultGroups.FLEET_RUNNER, FeatureScope.Domain, DefaultGroups.AddFleetRunner, DefaultGroups.RemoveFleetRunner),
	];

	/// <summary>Registers NetTiller with programmatic options and with defaults that record nothing.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="configure">Optional options callback.</param>
	/// <param name="serviceKey">Optional service key selecting a keyed credential domain.</param>
	/// <returns>The builder of the registration.</returns>
	internal static INetTillerBuilder AddNetTillerWithoutDefaultRecords(this IServiceCollection services, Action<NetTillerOptions>? configure = null, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		_ = DefaultSet.For(services, _quiet);
		return services.AddNetTiller(configure, serviceKey);
	}

	/// <summary>Registers NetTiller binding options from a configuration section, with defaults that record nothing.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="configurationSectionName">The configuration section name.</param>
	/// <param name="serviceKey">Optional service key selecting a keyed credential domain.</param>
	/// <param name="validateOptionsOnStart">When <see langword="true"/>, an invalid options instance fails application start.</param>
	/// <returns>The builder of the registration.</returns>
	internal static INetTillerBuilder AddNetTillerWithoutDefaultRecords(this IServiceCollection services, string configurationSectionName, string? serviceKey = null, bool validateOptionsOnStart = false)
	{
		ArgumentNullException.ThrowIfNull(services);

		_ = DefaultSet.For(services, _quiet);
		return services.AddNetTiller(configurationSectionName, serviceKey, validateOptionsOnStart);
	}
}
