// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>The settings of the dashboard engine.</summary>
public sealed class DashboardOptions
{
	/// <summary>Gets or sets the role whose holders may share a dashboard with everyone.</summary>
	/// <value><see langword="null"/> or empty for nobody.</value>
	public string? ShareWithEveryoneRole { get; set; }

	/// <summary>Gets or sets the role whose holders manage every dashboard. The server marks their principal.</summary>
	/// <value><see langword="null"/> or empty for nobody.</value>
	public string? AdministratorRole { get; set; }
}
