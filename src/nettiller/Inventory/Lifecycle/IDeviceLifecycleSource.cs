// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// A source of the end-of-sale and end-of-support dates of hardware models.
/// </summary>
public interface IDeviceLifecycleSource
{
	/// <summary>Gets the name of the source.</summary>
	/// <value>The name that reports use to say where a date comes from.</value>
	string Name { get; }
}
