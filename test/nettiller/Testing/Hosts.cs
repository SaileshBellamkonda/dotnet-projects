// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Builds the hosts of the tests: a container that holds the default drivers and two drivers of the tests' own, one whose platform lists the transport-authenticated login only and one whose platform lists the in-band dialog only.
/// </summary>
internal static class Hosts
{
	/// <summary>The device type of the platform that lists <see cref="TransportLoginStyle.TransportAuthenticated"/> only.</summary>
	internal const string TRANSPORT_ONLY = "transport_only";

	/// <summary>The device type of the platform that lists <see cref="TransportLoginStyle.InBandDialog"/> only.</summary>
	internal const string DIALOG_ONLY = "dialog_only";

	/// <summary>The host that the targets of the tests address.</summary>
	internal const string DEVICE_HOST = "device-1.example.test";

	/// <summary>The owner under which the tests select a protocol of their own making.</summary>
	internal const string TEST_OWNER = "GoldBull.NetTiller.Testing.Tests";

	/// <summary>Registers NetTiller for the default credential domain, with the default drivers and the two drivers of the tests.</summary>
	/// <param name="services">The service collection of the host.</param>
	/// <param name="configure">Optional options callback of the default domain.</param>
	/// <returns>The builder of the default credential domain.</returns>
	internal static INetTillerBuilder AddHost(this IServiceCollection services, Action<NetTillerOptions>? configure = null) =>
		services.AddNetTillerWithDefaultDrivers(configure).ConfigureDrivers(static drivers =>
		{
			_ = drivers.AddPlatformOf(TRANSPORT_ONLY, [TransportLoginStyle.TransportAuthenticated]);
			_ = drivers.AddPlatformOf(DIALOG_ONLY, [TransportLoginStyle.InBandDialog]);
		});

	/// <summary>Builds the container of a service collection the way a host does, with the scope and dependency checks on.</summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The container; the caller disposes it.</returns>
	internal static ServiceProvider Build(IServiceCollection services) =>
		services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

	/// <summary>Reads the records of one seam from the feature catalog of a container.</summary>
	/// <param name="provider">The container.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <returns>The records in force on the seam, in the order the catalog lists them.</returns>
	internal static FeatureRecord[] Records(IServiceProvider provider, string seam) =>
		[.. provider.GetRequiredService<FeatureCatalog>().Effective.Where(record => record.Seam == seam)];

	/// <summary>Reads every record that the verbs wrote on one seam from the feature catalog of a container, repeated writes included.</summary>
	/// <param name="provider">The container.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <returns>The records of the history on the seam, in the order they were written.</returns>
	internal static FeatureRecord[] History(IServiceProvider provider, string seam) =>
		[.. provider.GetRequiredService<FeatureCatalog>().History.Where(record => record.Seam == seam)];

	// A driver that is the generic driver under another name, whose platform accepts exactly the login styles that are given, so a call over a protocol with another login style is refused for it.
	private static IDriversBuilder AddPlatformOf(this IDriversBuilder drivers, string deviceType, IReadOnlyList<TransportLoginStyle> logins)
	{
		_ = AllDrivers.Registry.TryGetPlatform("generic", out PlatformDescriptor? generic);
		PlatformDescriptor platform = generic! with { Name = deviceType, Aliases = [], AcceptedLogins = logins };
		return drivers.AddDriver(platform, () => new DescriptorDriver(platform));
	}
}
