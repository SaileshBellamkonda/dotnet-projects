// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// The names a host, the alert service and the escalation workflow share. A running escalation depends on them.
/// </summary>
internal static class EscalationNames
{
	/// <summary>The name the escalation workflow is registered under.</summary>
	public const string WORKFLOW = "OpsRotaPlus/Escalate";

	/// <summary>The version of the escalation workflow.</summary>
	public const string VERSION = "V1";

	/// <summary>The name of the event that tells a run that the alert changed.</summary>
	public const string ALERT_ACTION_EVENT = "opsrotaplus-alert-action";

	/// <summary>Gets the instance id of the workflow that a rule starts for an alert. A rule runs once for an alert.</summary>
	/// <param name="alertId">The id of the alert.</param>
	/// <param name="ruleId">The id of the automation rule.</param>
	/// <returns>The instance id.</returns>
	public static string AutomationInstanceId(Guid alertId, Guid ruleId) => $"opsrotaplus-automation-{alertId:N}-{ruleId:N}";

	/// <summary>Gets the instance id of one escalation run of an alert.</summary>
	/// <param name="alertId">The id of the alert.</param>
	/// <param name="runNumber">The run number of the escalation.</param>
	/// <returns>The instance id.</returns>
	public static string InstanceId(Guid alertId, int runNumber)
		=> string.Create(CultureInfo.InvariantCulture, $"opsrotaplus-alert-{alertId:N}-{runNumber}");
}
