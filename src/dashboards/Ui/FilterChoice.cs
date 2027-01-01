// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DataSources;

namespace GoldBull.Dashboards.Ui;

// What is chosen for one declared filter; no values is no filter.
internal sealed record FilterChoice(DataFilterOperator Operator, IReadOnlyList<string> Values)
{
	public static string NameOf(DataFilterOperator comparison) => comparison switch
	{
		DataFilterOperator.In => "in",
		DataFilterOperator.StartsWith => "startsWith",
		_ => "equals",
	};
}
