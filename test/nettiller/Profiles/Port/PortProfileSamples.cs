// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Profiles.Port;

/// <summary>
/// The profiles, platforms and registries that the tests of the port-state profile are built from.
/// </summary>
internal static class PortProfileSamples
{
	/// <summary>The status command of the sample profile.</summary>
	internal const string STATUS = "show interfaces {interface}";

	/// <summary>The path an extension is validated under when it sits in a descriptor.</summary>
	internal const string PATH = "Extensions[port-state]";

	/// <summary>The name of the generic platform, which serves the terminal servers and is the one built-in driver a host cannot remove.</summary>
	internal const string GENERIC = "generic";

	/// <summary>Creates a profile with the lists, patterns and flags of a typical platform; it validates clean.</summary>
	/// <returns>A new profile every time, so two calls give equal profiles that share no list.</returns>
	internal static PortStateProfile Valid() => new()
	{
		StatusCommand = STATUS,
		DiagnosticCommands = [STATUS, "show interfaces {interface} description", "show logging | include {interface}"],
		ShutdownCommands = ["interface {interface}", "shutdown"],
		NoShutdownCommands = ["interface {interface}", "no shutdown"],
		AdminDownPatterns = ["is administratively down"],
		OperUpPatterns = ["line protocol is up"],
		OperDownPatterns = ["line protocol is down"],
		ErrDisabledPatterns = ["err-disabled"],
		NotFoundPatterns = ["Invalid interface", @"%\s*Invalid input detected"],
		ManagementInterfacePatterns = [@"^mgmt0(?:\.\d+)?$"],
		NamePattern = @"^(?<name>\S+) is ",
	};

	/// <summary>Creates a descriptor of a platform that is nothing but a name and aliases.</summary>
	/// <param name="name">The name of the platform.</param>
	/// <param name="aliases">The aliases of the platform.</param>
	/// <returns>A valid descriptor with no extension.</returns>
	internal static PlatformDescriptor Platform(string name, params IReadOnlyList<string> aliases) => new() { Name = name, Aliases = aliases };

	/// <summary>Creates a registry that serves the given platforms, each under its name and its aliases, and nothing else but the generic driver, which cannot be removed.</summary>
	/// <param name="platforms">The descriptors.</param>
	/// <returns>A registry whose built-in drivers, but the generic one, are removed.</returns>
	internal static DeviceDriverRegistry RegistryOf(params IReadOnlyList<PlatformDescriptor> platforms) => TestRegistries.Build(drivers => AddPlatforms(RemoveBuiltIns(drivers), platforms));

	/// <summary>Removes every built-in driver but the generic one, which is protected, the way a host removes the drivers it does not want.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same scope.</returns>
	internal static IDriversBuilder RemoveBuiltIns(IDriversBuilder drivers)
	{
		DeviceDriverRegistry builtIn = AllDrivers.Registry;
		foreach (string name in builtIn.DeviceTypes
			.Select(key => builtIn.TryGetPlatform(key, out PlatformDescriptor? platform) ? platform.Name : throw new InvalidOperationException($"The registry lists '{key}' but does not describe it."))
			.Distinct(StringComparer.Ordinal)
			.Where(static name => !string.Equals(name, GENERIC, StringComparison.Ordinal)))
		{
			_ = drivers.RemoveDriver(name);
		}

		return drivers;
	}

	/// <summary>Adds platforms to the drivers scope, each under its name and its aliases.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="platforms">The descriptors.</param>
	/// <returns>The same scope.</returns>
	internal static IDriversBuilder AddPlatforms(IDriversBuilder drivers, params IReadOnlyList<PlatformDescriptor> platforms)
	{
		foreach (PlatformDescriptor platform in platforms)
		{
			PlatformDescriptor descriptor = platform;
			_ = drivers.AddDriver(descriptor, () => new PlatformDriver(descriptor));
		}

		return drivers;
	}

	/// <summary>Builds the registry of a container that applies a callback of the drivers scope, and the catalog of what the callback did.</summary>
	/// <param name="configure">The callback.</param>
	/// <returns>The registry and the catalog the container resolves.</returns>
	internal static (DeviceDriverRegistry Registry, FeatureCatalog Catalog) Resolve(Action<IDriversBuilder> configure)
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureDrivers(configure);
		using ServiceProvider provider = services.BuildServiceProvider();
		return (provider.GetRequiredService<DeviceDriverRegistry>(), provider.GetRequiredService<FeatureCatalog>());
	}
}
