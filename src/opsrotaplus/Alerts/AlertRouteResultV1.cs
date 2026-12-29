// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Alerts;

/// <summary>The alerts of a delivery and the rules that could not be evaluated.</summary>
public sealed record AlertRouteResultV1
{
	/// <summary>Gets the routes.</summary>
	/// <value>One entry for each alert of the delivery.</value>
	public required IReadOnlyList<AlertRouteV1> Routes { get; init; }

	/// <summary>Gets the invalid rules.</summary>
	/// <value>The positions, counted from zero, of the rules that could not be evaluated and so matched nothing.</value>
	public IReadOnlyList<int> InvalidRules { get; init; } = [];
}
