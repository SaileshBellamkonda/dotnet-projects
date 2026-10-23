// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// What the tests of the drivers scope share: the definitions of a driver of the tests' own making, a way to run a callback against the scope and read the registry and the catalog that result.
/// </summary>
internal static class DriverScopes
{
	/// <summary>The owner of the verbs of this assembly.</summary>
	internal const string OWNER = TestDriverDefinitions.OWNER;

	/// <summary>Another package, for the tests of two owners on one key.</summary>
	internal const string OTHER_OWNER = "Contoso.NetTiller.Drivers";

	private static readonly ConcurrentDictionary<string, DriverDefinition> _definitions = new(StringComparer.Ordinal);

	/// <summary>Creates the definition of a driver that is nothing but a description, under a name.</summary>
	/// <param name="name">The name of the platform, which is the key.</param>
	/// <param name="group">The group.</param>
	/// <param name="aliases">The aliases of the platform.</param>
	/// <returns>The definition; the same object for the same arguments, as the definition of a verb that holds its description in a static field is, so that adding it again is recognized as the same item.</returns>
	internal static DriverDefinition Definition(string name, string group = "Acme", params ReadOnlySpan<string> aliases)
	{
		string[] names = [.. aliases];
		return _definitions.GetOrAdd($"{name}|{group}|{string.Join(',', names)}", _ => new DriverDefinition(group, new PlatformDescriptor { Name = name, Aliases = names }, static platform => new DescriptorDriver(platform)));
	}

	/// <summary>Runs a callback against the drivers scope of a new registration of NetTiller.</summary>
	/// <param name="configure">The callback.</param>
	/// <returns>The service collection the callback ran against.</returns>
	internal static ServiceCollection Configure(Action<IDriversBuilder> configure)
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureDrivers(configure);
		return services;
	}

	/// <summary>Resolves the driver registry of a service collection.</summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The registry the container resolves.</returns>
	internal static DeviceDriverRegistry RegistryOf(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<DeviceDriverRegistry>();
	}

	/// <summary>Reads the catalog of a service collection.</summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The catalog the container resolves.</returns>
	internal static FeatureCatalog CatalogOf(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<FeatureCatalog>();
	}

	/// <summary>Reads the findings about one seam.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="seam">The seam.</param>
	/// <returns>The findings, in the order they were recorded.</returns>
	internal static List<FeatureFinding> Findings(IServiceCollection services, string seam) => [.. CatalogOf(services).Findings.Where(finding => finding.Seam == seam)];

	/// <summary>Reads the descriptor of a key.</summary>
	/// <param name="registry">The registry.</param>
	/// <param name="deviceType">The key.</param>
	/// <returns>The descriptor.</returns>
	internal static PlatformDescriptor Read(DeviceDriverRegistry registry, string deviceType)
	{
		bool found = registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform);
		Assert.True(found, deviceType);
		Assert.NotNull(platform);
		return platform;
	}
}
