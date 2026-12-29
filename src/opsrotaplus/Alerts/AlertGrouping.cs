// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Alerts;

/// <summary>Says what becomes one OpsRotaPlus alert.</summary>
public enum AlertGrouping
{
	/// <summary>One alert for each group of the sender.</summary>
	Group = 0,

	/// <summary>One alert for each member alert.</summary>
	Alert = 1
}
