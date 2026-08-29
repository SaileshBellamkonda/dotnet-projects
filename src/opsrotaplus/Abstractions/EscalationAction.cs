// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Defines the actions that can be taken during incident escalation workflows in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// <para>
/// This enumeration specifies the types of actions that can be executed when an escalation rule is triggered. Actions are configured in escalation matrices and executed based on conditions, delays, and target specifications.
/// </para>
/// <para>
/// <b>Usage Scenarios:</b>
/// <list type="bullet">
/// <item>Configuring escalation matrices for multi-level incident management</item>
/// <item>Defining notification and reassignment workflows for operational control</item>
/// <item>Automating incident response and task delegation</item>
/// <item>Tracking escalation actions for auditing and compliance</item>
/// </list>
/// </para>
/// <para>
/// <b>Integration:</b> Used in conjunction with <see cref="EscalationMatrix"/> and <see cref="NotificationType"/> to define complete escalation workflows.
/// </para>
/// </remarks>
/// <seealso cref="EscalationMatrix"/>
/// <seealso cref="NotificationType"/>
public enum EscalationAction
{
	/// <summary>
	/// Sends a notification to the specified user or group.
	/// </summary>
	/// <remarks>
	/// Triggers notification delivery via the configured <see cref="NotificationType"/> (e.g., email, SMS, phone call). The target recipient is specified in the escalation matrix entry.
	/// </remarks>
	Notify,

	/// <summary>
	/// Reassigns the incident or task to another group.
	/// </summary>
	/// <remarks>
	/// Transfers ownership and responsibility to the target group specified in the escalation matrix. Useful for multi-tier support models and workload distribution.
	/// </remarks>
	Reassign
}
