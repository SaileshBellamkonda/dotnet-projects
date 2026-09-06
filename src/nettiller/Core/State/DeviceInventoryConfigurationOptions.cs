// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// The options of <see cref="ConfigurationDeviceInventorySource"/>: which configuration section lists the devices, the name of the source, and how many entries the section may hold and how long a field may be.
/// </summary>
/// <remarks>
/// <para>
/// The section is an array of entries (see <see cref="ConfigurationDeviceInventorySource"/> for the shape). The limits bound what one listing can cost: a section with more than <see cref="MaxEntries"/> entries or a field longer than
/// <see cref="MaxFieldChars"/> characters is refused whole. The limits are options of the host and not members of the section, so a configuration cannot raise them.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class DeviceInventoryConfigurationOptions
{
	/// <summary>The default value of <see cref="SectionPath"/>.</summary>
	public const string DEFAULT_SECTION_PATH = "NetTiller:Inventory";

	/// <summary>The default value of <see cref="Name"/>.</summary>
	public const string DEFAULT_NAME = "configuration";

	/// <summary>The default value of <see cref="MaxEntries"/>.</summary>
	public const int DEFAULT_MAX_ENTRIES = DeviceInventoryFileOptions.DEFAULT_MAX_ENTRIES;

	/// <summary>The default value of <see cref="MaxFieldChars"/>: 1 Ki characters.</summary>
	public const int DEFAULT_MAX_FIELD_CHARS = DeviceInventoryFileOptions.DEFAULT_MAX_FIELD_CHARS;

	/// <summary>Gets the path of the configuration section that lists the devices.</summary>
	/// <value>A configuration path, with <c>:</c> between its segments; <see cref="DEFAULT_SECTION_PATH"/> by default. It is not blank.</value>
	public string SectionPath { get; init; } = DEFAULT_SECTION_PATH;

	/// <summary>Gets the name of the source (<see cref="IDeviceInventorySource.Name"/>).</summary>
	/// <value>One to 64 letters, digits, dots, hyphens and underscores; <see cref="DEFAULT_NAME"/> by default. Give each configuration source of a container its own name.</value>
	public string Name { get; init; } = DEFAULT_NAME;

	/// <summary>Gets the most entries the section may hold.</summary>
	/// <value>From 1 to 1,000,000; <see cref="DEFAULT_MAX_ENTRIES"/> by default.</value>
	public int MaxEntries { get; init; } = DEFAULT_MAX_ENTRIES;

	/// <summary>Gets the most characters of one field: a name, a host, an attribute key or an attribute value.</summary>
	/// <value>From 16 to 65,536 characters; <see cref="DEFAULT_MAX_FIELD_CHARS"/> by default.</value>
	public int MaxFieldChars { get; init; } = DEFAULT_MAX_FIELD_CHARS;
}
