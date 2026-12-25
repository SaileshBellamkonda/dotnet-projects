// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// The options of one <see cref="NautobotInventorySource"/>: how it reaches its server, which devices it lists and how a device becomes an entry.
/// </summary>
/// <remarks>
/// <see cref="InventoryDeviceOptions.CredentialDomainField"/> calls the place of a device <c>location</c>. A platform that <see cref="InventoryDeviceOptions.PlatformMap"/> does not list gives the
/// Netmiko driver of the server, or else its network driver.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class NautobotInventoryOptions : InventoryDeviceOptions
{
	/// <summary>The default value of <see cref="InventoryServerOptions.Name"/>.</summary>
	public const string DEFAULT_NAME = "nautobot";

	/// <summary>Initializes a new instance of the <see cref="NautobotInventoryOptions"/> class.</summary>
	public NautobotInventoryOptions()
		: base(DEFAULT_NAME, siteField: "location")
	{
	}

	/// <summary>Gets the filters of the listing.</summary>
	/// <value>Active devices by default.</value>
	public NautobotDeviceFilters Filters { get; } = new();

	// What answers the requests instead of the network, for the tests of a source that the container makes.
	internal HttpMessageHandler? Handler { get; set; }
}
