// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.OpsRotaPlus.Alerts;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Settings of the alert intake.
/// </summary>
public sealed class OpsRotaPlusIntakeOptions
{
	/// <summary>Gets the sources by hook name.</summary>
	/// <value>How the deliveries of each hook are read, routed and grouped; names are compared without case.</value>
	public IDictionary<string, AlertSourceOptions> Sources { get; } = new Dictionary<string, AlertSourceOptions>(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets or sets the assignment group in which the alert about a delivery that could not be applied is opened.</summary>
	/// <value>
	/// The <c>AssignmentGroup.Id</c>. Its escalation levels are paged, and the fallback group when it has none. Required unless
	/// <see cref="OpsRotaPlusStepsOptions.AllowNoFallbackGroup"/> is set.
	/// </value>
	public Guid? FailureAssignmentGroupId { get; set; }
}
