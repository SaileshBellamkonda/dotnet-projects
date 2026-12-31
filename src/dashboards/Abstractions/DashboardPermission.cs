// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>What a user may do with a dashboard shared with them.</summary>
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "A permission of a share, not a code access permission.")]
public enum DashboardPermission
{
	/// <summary>Read it and copy it.</summary>
	View = 0,

	/// <summary>Also change it.</summary>
	Edit = 1,
}
