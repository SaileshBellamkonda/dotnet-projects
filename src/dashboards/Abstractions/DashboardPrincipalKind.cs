// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>Who a share names.</summary>
public enum DashboardPrincipalKind
{
	/// <summary>One user. The screens and the engine do not offer it.</summary>
	User = 0,

	/// <summary>Everyone with a role.</summary>
	Role = 1,

	/// <summary>Everyone signed in.</summary>
	Everyone = 2,
}
