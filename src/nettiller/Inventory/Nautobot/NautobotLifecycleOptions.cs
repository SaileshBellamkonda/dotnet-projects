// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// Settings of <see cref="NautobotLifecycleSource"/>: the server, which holds the data of the Device Lifecycle app.
/// </summary>
/// <remarks>The settings are apart from those of the inventory source, so the two can use different tokens or read different servers.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class NautobotLifecycleOptions : InventoryServerOptions
{
	private const string DEFAULT_NAME = "nautobot";

	/// <summary>Initializes a new instance of the <see cref="NautobotLifecycleOptions"/> class.</summary>
	public NautobotLifecycleOptions()
		: base(DEFAULT_NAME)
	{
	}

	// The test double of the server; null uses the handler of the shared reader.
	internal HttpMessageHandler? Handler { get; set; }
}
