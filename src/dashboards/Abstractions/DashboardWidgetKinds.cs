// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>The widget kinds this version renders.</summary>
public static class DashboardWidgetKinds
{
	/// <summary>One number.</summary>
	public const string Stat = "stat";

	/// <summary>Values over time.</summary>
	public const string TimeSeries = "timeSeries";

	/// <summary>Values by category.</summary>
	public const string Bar = "bar";

	/// <summary>Rows and columns.</summary>
	public const string Table = "table";

	/// <summary>A text of the author.</summary>
	public const string Text = "text";
}
