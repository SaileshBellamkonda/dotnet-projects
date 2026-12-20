// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Drivers.Platforms;

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// The built-in driver set: one registration per platform, with the device type keys derived from the description of the platform.
/// </summary>
/// <remarks>
/// <para>
/// To add a platform, add one <see cref="PlatformRegistration"/> to the table, with the description and a factory that creates a new driver for every call. Nothing else changes, unless the platform
/// names a file-transfer command set the built-in set does not have: that command set is added in <see cref="CreateCommandSets"/>.
/// </para>
/// <para>
/// Each platform belongs to a group, the vendor that supplies it (<see cref="GENERIC_GROUP"/> and <see cref="ENDPOINT_GROUP"/> are the groups of the library; the vendor packages add their own): the drivers scope removes the drivers of a group together. The generic platform, which serves the terminal servers
/// too, is protected from removal; <c>endpoint_only</c>, the platform of a device without a shell, is in a group of its own and is not. <see cref="CreateEntries"/> hands the table to the driver model, which is where a host changes it; <see cref="CreateBuilder"/> builds the frozen registry of the library from the same table.
/// </para>
/// <para>
/// The keys are the names of the platforms: each name (<see cref="PlatformDescriptor.Name"/> and every one of <see cref="PlatformDescriptor.Aliases"/>) is one key, so the registry holds 4 keys for the 2 platforms. A key
/// names a platform and no protocol: the session protocols a platform accepts are those whose login style its description lists (<see cref="PlatformDescriptor.AcceptedLogins"/>), and the credential domain of a call selects the one it uses. A test
/// fails the build when the keys and the descriptions drift apart.
/// </para>
/// </remarks>
internal static class DefaultDrivers
{
	/// <summary>The group of the generic platform, which serves the terminal servers too and is protected from removal.</summary>
	internal const string GENERIC_GROUP = "Generic";

	/// <summary>The group of the platform of a device without a shell, apart from the generic one, so removing either group leaves the other.</summary>
	internal const string ENDPOINT_GROUP = "EndpointOnly";

	private static readonly PlatformRegistration[] _platforms =
	[
		// A terminal server is a device whose platform is not known, so it needs nothing the generic platform does not give.
		new(GenericPlatform.Descriptor, static () => new TerminalServerDriver()) { Group = GENERIC_GROUP, Protected = true },

		// A device that only endpoint protocols reach still has a device type, which audit, policy and telemetry name.
		new(EndpointOnlyPlatform.Descriptor, static () => new EndpointOnlyDriver()) { Group = ENDPOINT_GROUP },
	];

	/// <summary>Gets the description of every platform of the built-in set.</summary>
	/// <value>One descriptor per platform, in the order of the table.</value>
	internal static IReadOnlyList<PlatformDescriptor> Platforms { get; } = [.. _platforms.Select(static registration => registration.Platform)];

	/// <summary>Creates a builder holding every built-in registration.</summary>
	/// <returns>A new builder.</returns>
	internal static DeviceDriverRegistryBuilder CreateBuilder()
	{
		DeviceDriverRegistryBuilder builder = new();
		foreach (DriverEntry entry in CreateEntries())
		{
			entry.AddTo(builder);
		}

		foreach (FileTransferCommandSet commandSet in CreateCommandSets())
		{
			_ = builder.AddFileTransferCommandSet(commandSet);
		}

		return builder;
	}

	/// <summary>Creates the entries of the built-in drivers, for the driver model.</summary>
	/// <returns>One new entry per platform of the table, owned by the library, in the order of the table. The entries are not shared: the model changes them.</returns>
	internal static IReadOnlyList<DriverEntry> CreateEntries() => [.. _platforms.Select(static registration => registration.ToEntry())];

	/// <summary>Creates the built-in file-transfer command sets, which the descriptors name through <see cref="PlatformDescriptor.FileTransferPlatform"/>: none, because the command sets belong to the vendor packages that add them with their drivers.</summary>
	/// <returns>An empty list.</returns>
	internal static IReadOnlyList<FileTransferCommandSet> CreateCommandSets() => [];

	/// <summary>A platform of the built-in set: its description, the factory of its driver, its group and whether it is protected from removal.</summary>
	/// <param name="Platform">The description of the platform.</param>
	/// <param name="Factory">Creates a new driver for every call.</param>
	internal sealed record PlatformRegistration(PlatformDescriptor Platform, Func<DeviceDriver> Factory)
	{
		/// <summary>Gets the group the platform belongs to.</summary>
		public string Group { get; init; } = string.Empty;

		/// <summary>Gets whether the platform is protected from removal.</summary>
		public bool Protected { get; init; }

		/// <summary>Creates the entry of the driver model for the platform.</summary>
		/// <returns>A new entry, owned by the library.</returns>
		public DriverEntry ToEntry()
		{
			Func<DeviceDriver> factory = Factory;
			DriverDefinition definition = new(Group, Platform, _ => factory());
			return new DriverEntry(FeatureOwners.CORE, definition, Protected);
		}

		/// <summary>Registers the keys of the platform: its name and its aliases.</summary>
		/// <param name="builder">The registry builder.</param>
		public void AddTo(DeviceDriverRegistryBuilder builder) => ToEntry().AddTo(builder);
	}
}
