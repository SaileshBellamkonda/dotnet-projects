// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>An action an authorizer decides about.</summary>
public enum DashboardAction
{
	/// <summary>Create a dashboard, a copy included.</summary>
	Create = 0,

	/// <summary>Read a dashboard.</summary>
	View = 1,

	/// <summary>Change a dashboard.</summary>
	Edit = 2,

	/// <summary>Delete a dashboard.</summary>
	Delete = 3,

	/// <summary>Change the shares of a dashboard.</summary>
	Share = 4,

	/// <summary>Share a dashboard with everyone signed in.</summary>
	ShareWithEveryone = 5,
}
