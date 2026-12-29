// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Alerts;

/// <summary>How the deliveries of one hook are read, routed and grouped.</summary>
public sealed class AlertSourceOptions
{
	/// <summary>Gets or sets the format.</summary>
	/// <value>The payload format.</value>
	public AlertFormat Format { get; set; }

	/// <summary>Gets or sets the default assignment group.</summary>
	/// <value>The assignment group of an alert that no rule matches.</value>
	public Guid? DefaultAssignmentGroup { get; set; }

	/// <summary>Gets the rules.</summary>
	/// <value>The routing rules, tried in order.</value>
	public IList<AlertRoutingRule> Rules { get; } = [];

	/// <summary>Gets or sets the group by.</summary>
	/// <value>What becomes one alert.</value>
	public AlertGrouping GroupBy { get; set; }

	/// <summary>Gets or sets the severity label.</summary>
	/// <value>The label that holds the severity.</value>
	public string SeverityLabel { get; set; } = "severity";

	/// <summary>Gets the severity map.</summary>
	/// <value>
	/// The severity of each value of <see cref="SeverityLabel"/>, without regard to case. It starts with the names
	/// <c>critical</c>, <c>high</c>, <c>medium</c> and <c>low</c>.
	/// </value>
	public IDictionary<string, AlertSeverity> SeverityMap { get; } = new Dictionary<string, AlertSeverity>(StringComparer.OrdinalIgnoreCase)
	{
		["critical"] = AlertSeverity.Critical,
		["high"] = AlertSeverity.High,
		["medium"] = AlertSeverity.Medium,
		["low"] = AlertSeverity.Low
	};

	/// <summary>Gets or sets the default severity.</summary>
	/// <value>The severity of an alert without a known one; <see langword="null"/> leaves it to the alert service.</value>
	public AlertSeverity? DefaultSeverity { get; set; }

	/// <summary>Gets or sets the ticket label.</summary>
	/// <value>The label that holds the ticket reference, or <see langword="null"/> to read none.</value>
	public string? TicketLabel { get; set; }

	/// <summary>Gets the generic.</summary>
	/// <value>The paths of the generic format.</value>
	public GenericAlertOptions Generic { get; } = new();
}
