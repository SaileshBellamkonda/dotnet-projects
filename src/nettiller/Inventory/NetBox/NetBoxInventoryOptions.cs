// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// The options of one <see cref="NetBoxInventorySource"/>: how it reaches its server, which devices it lists and how a device becomes an entry.
/// </summary>
/// <remarks>A token that starts with <c>nbt_</c> is sent as a bearer token. <see cref="InventoryDeviceOptions.CredentialDomainField"/> calls the place of a device <c>site</c>.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class NetBoxInventoryOptions : InventoryDeviceOptions
{
	/// <summary>The default value of <see cref="InventoryServerOptions.Name"/>.</summary>
	public const string DEFAULT_NAME = "netbox";

	/// <summary>Initializes a new instance of the <see cref="NetBoxInventoryOptions"/> class.</summary>
	public NetBoxInventoryOptions()
		: base(DEFAULT_NAME, siteField: "site")
	{
	}

	/// <summary>Gets the filters of the listing.</summary>
	/// <value>Active devices by default.</value>
	public NetBoxDeviceFilters Filters { get; } = new();

	// What answers the requests instead of the network, for the tests of a source that the container makes.
	internal HttpMessageHandler? Handler { get; set; }
}
