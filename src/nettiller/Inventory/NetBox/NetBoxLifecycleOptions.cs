// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// The options of one <see cref="NetBoxLifecycleSource"/>.
/// </summary>
/// <remarks>A token that starts with <c>nbt_</c> is sent as a bearer token.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class NetBoxLifecycleOptions : InventoryServerOptions
{
	/// <summary>The default value of <see cref="InventoryServerOptions.Name"/>.</summary>
	public const string DEFAULT_NAME = "netbox";

	/// <summary>Initializes a new instance of the <see cref="NetBoxLifecycleOptions"/> class.</summary>
	public NetBoxLifecycleOptions()
		: base(DEFAULT_NAME)
	{
	}

	// What answers the requests instead of the network, for the tests of a source that the container makes.
	internal HttpMessageHandler? Handler { get; set; }
}
