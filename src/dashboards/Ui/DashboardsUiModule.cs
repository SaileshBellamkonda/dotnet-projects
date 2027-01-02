// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards.Ui;

/// <summary>The identifiers of the dashboard screens.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public static class DashboardsUiModule
{
	/// <summary>The id of the UI module.</summary>
	public const string ID = "dashboards";

	/// <summary>The stylesheet of the screens.</summary>
	public const string STYLE_SHEET = "_content/GoldBull.Dashboards.Ui/dashboards-ui.css";
}
