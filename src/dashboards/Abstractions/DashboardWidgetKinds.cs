// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>The widget kinds this version renders.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public static class DashboardWidgetKinds
{
	/// <summary>One number.</summary>
	public const string STAT = "stat";

	/// <summary>Values over time.</summary>
	public const string TIME_SERIES = "timeSeries";

	/// <summary>Values by category.</summary>
	public const string BAR = "bar";

	/// <summary>Rows and columns.</summary>
	public const string TABLE = "table";

	/// <summary>A text of the author.</summary>
	public const string TEXT = "text";
}
