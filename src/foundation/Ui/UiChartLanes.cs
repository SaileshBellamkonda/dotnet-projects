// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// The categorical chart colours that the theming contract of the component kit provides.
/// </summary>
/// <remarks>
/// <para>
/// A theme gives the lanes their colours through the custom properties <c>--ui-chart-lane-0</c> up to the last lane,
/// <c>Count - 1</c>. A chart takes the lane <c>index % Count</c>, so more series than lanes repeat the colours; a lane
/// is therefore never the only thing that tells two series apart.
/// </para>
/// <para>
/// A theme that sets none of them gets colours made from Lumeo's chart variables: the first five lanes take
/// <c>--color-chart-1</c> to <c>--color-chart-5</c>, and the other three mix two of those each, so every lane follows the
/// colour scheme.
/// </para>
/// </remarks>
public static class UiChartLanes
{
	/// <summary>
	/// Gets the number of chart lane colours.
	/// </summary>
	/// <value>The count of the <c>--ui-chart-lane-*</c> custom properties.</value>
	public static int Count => 8;
}
