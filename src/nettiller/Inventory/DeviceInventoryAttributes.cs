// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// The names of the attributes of a <see cref="DeviceInventoryEntry"/> that inventory sources fill and the lifecycle report reads.
/// </summary>
/// <remarks>
/// <para>
/// A source sets the attributes it knows and leaves the others out. A custom field of a server is kept under <see cref="CUSTOM_PREFIX"/> followed by its name.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class DeviceInventoryAttributes
{
	/// <summary>The name of the manufacturer of the hardware.</summary>
	public const string MANUFACTURER = "manufacturer";

	/// <summary>The hardware model.</summary>
	public const string MODEL = "model";

	/// <summary>The part number of the hardware model.</summary>
	public const string PART_NUMBER = "partNumber";

	/// <summary>The serial number of the device.</summary>
	public const string SERIAL_NUMBER = "serialNumber";

	/// <summary>The platform as the inventory names it, kept also when it has no device type.</summary>
	public const string PLATFORM = "platform";

	/// <summary>The role of the device.</summary>
	public const string ROLE = "role";

	/// <summary>The site of the device.</summary>
	public const string SITE = "site";

	/// <summary>The tags of the device, separated by commas.</summary>
	public const string TAGS = "tags";

	/// <summary>The status of the device in the inventory.</summary>
	public const string STATUS = "status";

	/// <summary>The start of the name of an attribute that holds a custom field.</summary>
	public const string CUSTOM_PREFIX = "custom.";
}
