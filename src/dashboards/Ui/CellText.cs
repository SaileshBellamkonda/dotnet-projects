// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using GoldBull.DataSources;

namespace GoldBull.Dashboards.Ui;

// How a cell reads. Instants are shown by the LocalTime component where the screen has room for one.
internal static class CellText
{
	public static string Of(DataValue value) => value.Type switch
	{
		DataValueType.Text => value.GetText(),
		DataValueType.Integer => value.GetInteger().ToString("N0", CultureInfo.InvariantCulture),
		DataValueType.Number => value.GetNumber().ToString("#,0.##", CultureInfo.InvariantCulture),
		DataValueType.Boolean => value.GetBoolean() ? "Yes" : "No",
		DataValueType.Instant => value.GetInstant().ToString("u", CultureInfo.InvariantCulture),
		DataValueType.Duration => value.GetDuration().ToString("c", CultureInfo.InvariantCulture),
		_ => string.Empty,
	};
}
