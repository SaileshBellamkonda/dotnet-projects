// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Resolves the config family of a device type: the one table of the library that says which volatile-line patterns <see cref="ConfigNormalizer"/> applies to the configuration of a device type.
/// </summary>
/// <remarks>
/// <para>
/// A device type resolves in this order. First the <b>name rules</b>, which are data that keeps the family a stored
/// snapshot hash was made with: the library holds none, because every vendor that had one now ships it in its own
/// package. Then the <b>platform</b>: the family of the description of the platform the device type names. Then the
/// switches of a prefix that
/// a package added. Everything else applies every family, which is safe because each pattern is anchored to a sentinel only its own platform prints.
/// </para>
/// <para>
/// The device type is trimmed of white space first, and names are compared without regard to case. A device type with a suffix such as <c>_ssh</c> is not a platform name; it falls to a switch of a prefix or applies every family.
/// </para>
/// <para>
/// Where the platform comes from is the difference between the two tables. <see cref="BuiltIn"/> lists the names and aliases of the built-in platforms as data, so a normalizer made with the public constructor needs no
/// container and no driver registry. <see cref="For"/> reads the platform from a driver registry, so a platform that a host registered is normalized by its own family, and a built-in platform that the host removed
/// has none left. The name rules are the same for both.
/// </para>
/// <para>
/// A package can add switches of its own to the table of a container (<see cref="ConfigBuilderExtensions.AddConfigFamilyName"/>, <see cref="ConfigBuilderExtensions.AddConfigFamilyPrefix"/>). A switch of a name is looked at first, ahead of the name rules, and a switch of
/// a prefix after the platform, in the order the prefixes were added. Both are matched ignoring case, like the rest of the table.
/// </para>
/// </remarks>
internal sealed class ConfigFamilyTable
{
	// The names whose family is not the one the description of their platform declares, or that no description covers.
	private static readonly FrozenDictionary<string, ConfigFamilyId> _nameRules = new Dictionary<string, ConfigFamilyId>(StringComparer.OrdinalIgnoreCase)
	{
		// The library holds no name rule: a vendor package that needs one adds it as a switch of its own.
	}.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

	private readonly FrozenDictionary<string, ConfigFamilyId>? _platformFamilies;

	private readonly DeviceDriverRegistry? _registry;

	private readonly IReadOnlyDictionary<string, ConfigFamilyId>? _nameSwitches;

	private readonly IReadOnlyList<KeyValuePair<string, ConfigFamilyId>>? _prefixSwitches;

	private ConfigFamilyTable(
		FrozenDictionary<string, ConfigFamilyId>? platformFamilies,
		DeviceDriverRegistry? registry,
		IReadOnlyDictionary<string, ConfigFamilyId>? nameSwitches = null,
		IReadOnlyList<KeyValuePair<string, ConfigFamilyId>>? prefixSwitches = null)
	{
		_platformFamilies = platformFamilies;
		_registry = registry;
		_nameSwitches = nameSwitches;
		_prefixSwitches = prefixSwitches;
	}

	/// <summary>Gets the family of every name and alias of the built-in platforms, as the descriptions of the platforms declare it.</summary>
	/// <value>
	/// A case-insensitive dictionary of platform name to family, with an entry for every platform of the built-in set, including a platform that applies every family and the names of platforms whose drivers a
	/// vendor project may provide later. The name rules are not part of it.
	/// </value>
	internal static FrozenDictionary<string, ConfigFamilyId> BuiltInPlatformFamilies { get; } = new Dictionary<string, ConfigFamilyId>(StringComparer.OrdinalIgnoreCase)
	{
		["generic"] = ConfigFamilyId.All,
		["generic_termserver"] = ConfigFamilyId.All,
		["terminal_server"] = ConfigFamilyId.All,
		["endpoint_only"] = ConfigFamilyId.All,
	}.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets the table that knows the built-in platforms by name, for a normalizer that has no driver registry.</summary>
	/// <value>The shared table; the public constructor of <see cref="ConfigNormalizer"/> reads it.</value>
	internal static ConfigFamilyTable BuiltIn { get; } = new(BuiltInPlatformFamilies, registry: null);

	/// <summary>Creates a table that reads the platforms from a driver registry.</summary>
	/// <param name="registry">The registry; a device type resolves to the family of the description of the platform it names there.</param>
	/// <param name="nameSwitches">The device type names that a package switched to a family, compared ignoring case, or <see langword="null"/> for none.</param>
	/// <param name="prefixSwitches">The prefixes that a package switched to a family, in the order they were added, or <see langword="null"/> for none.</param>
	/// <returns>A table over <paramref name="registry"/> and the switches.</returns>
	internal static ConfigFamilyTable For(DeviceDriverRegistry registry, IReadOnlyDictionary<string, ConfigFamilyId>? nameSwitches = null, IReadOnlyList<KeyValuePair<string, ConfigFamilyId>>? prefixSwitches = null)
	{
		ArgumentNullException.ThrowIfNull(registry);

		return new ConfigFamilyTable(platformFamilies: null, registry, nameSwitches, prefixSwitches);
	}

	/// <summary>Resolves the family of a device type.</summary>
	/// <param name="deviceType">The device type; <see langword="null"/>, blank or unrecognized yields <see cref="ConfigFamilyId.All"/>.</param>
	/// <returns>The family; <see cref="ConfigFamilyId.None"/> for a platform without volatile patterns (for example <c>linux</c>).</returns>
	/// <remarks>
	/// A table over a driver registry lets the registry create the driver of the platform once to read its description, so an exception that the factory of that driver throws is thrown here. The order of the rules is the
	/// name rules, then the platform that the registry has for the name, then the switches of a prefix: a platform that is registered decides its family, also when its description leaves it at <see cref="ConfigFamilyId.All"/>.
	/// </remarks>
	internal ConfigFamilyId Resolve(string? deviceType)
	{
		if (string.IsNullOrWhiteSpace(deviceType))
		{
			return ConfigFamilyId.All;
		}

		string key = deviceType.Trim();
		if (_nameSwitches is not null && _nameSwitches.TryGetValue(key, out ConfigFamilyId switched))
		{
			return switched;
		}

		if (_nameRules.TryGetValue(key, out ConfigFamilyId named))
		{
			return named;
		}

		if (TryGetPlatformFamily(key, out ConfigFamilyId platform))
		{
			return platform;
		}

		if (_prefixSwitches is not null)
		{
			foreach (KeyValuePair<string, ConfigFamilyId> prefixSwitch in _prefixSwitches)
			{
				if (key.StartsWith(prefixSwitch.Key, StringComparison.OrdinalIgnoreCase))
				{
					return prefixSwitch.Value;
				}
			}
		}

		return ConfigFamilyId.All;
	}

	private bool TryGetPlatformFamily(string key, out ConfigFamilyId family)
	{
		if (_platformFamilies is not null)
		{
			return _platformFamilies.TryGetValue(key, out family);
		}

		if (_registry is not null && _registry.TryGetPlatform(key, out PlatformDescriptor? platform))
		{
			family = platform.ConfigFamily;
			return true;
		}

		family = ConfigFamilyId.All;
		return false;
	}
}
