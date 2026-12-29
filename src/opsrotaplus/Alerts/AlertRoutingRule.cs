// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Alerts;

/// <summary>Sends the alerts that match a condition to an assignment group.</summary>
public sealed class AlertRoutingRule
{
	/// <summary>Gets or sets the condition.</summary>
	/// <value>A JSON Logic rule with one operator, such as <c>{"==":[{"var":"labels.team"},"db"]}</c>.</value>
	public string Condition { get; set; } = string.Empty;

	/// <summary>Gets or sets the assignment group id.</summary>
	/// <value>The assignment group of a matching alert.</value>
	public Guid AssignmentGroupId { get; set; }
}
