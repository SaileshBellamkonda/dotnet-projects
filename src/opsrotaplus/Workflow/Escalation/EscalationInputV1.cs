// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// The input of one run of the escalation. It carries no alert data and no actor.
/// </summary>
/// <param name="AlertId">The id of the alert.</param>
/// <param name="RunNumber">The run number of this escalation.</param>
/// <param name="PlanNumber">The plan number the run starts with. A run that continues as new carries it, or its pages would count as sent.</param>
/// <param name="AssignmentGroupId">The assignment group whose levels are used.</param>
/// <param name="Repeats">How many times the levels are gone through again after the first pass.</param>
/// <param name="Mode">What the run does.</param>
/// <param name="MaxReassignments">How often the run may move on to another group.</param>
/// <param name="DeliveryCheckAfter">How long after a text message or call its delivery is checked; zero or less checks nothing.</param>
internal sealed record EscalationInputV1(Guid AlertId, int RunNumber, int PlanNumber, Guid AssignmentGroupId, int Repeats, EscalationModeV1 Mode, int MaxReassignments, TimeSpan DeliveryCheckAfter) : BaseInput;
