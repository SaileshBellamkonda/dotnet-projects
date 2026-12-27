// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// The input of the step that pages one user, or posts to the channel of one group, on one channel.
/// </summary>
/// <param name="AlertId">The id of the alert.</param>
/// <param name="RunNumber">The run number of the escalation that asks. The step answers that it is superseded when the alert holds another one.</param>
/// <param name="PlanNumber">The plan number of the run. It is raised each time the levels are planned again, so the same person can be paged again.</param>
/// <param name="Repeat">How many times the levels were gone through before this pass, starting at zero.</param>
/// <param name="Level">The level number.</param>
/// <param name="UserId">The id of the user to page, or <see langword="null"/> for a post to a group. The step looks up the address, which never enters the history.</param>
/// <param name="Channel">The channel to page on.</param>
/// <param name="GroupId">The id of the group to post to, or <see langword="null"/> when a user is paged. Exactly one of the two ids is set.</param>
public sealed record NotifyRecipientRequestV1(Guid AlertId, int RunNumber, int PlanNumber, int Repeat, int Level, Guid? UserId, NotificationType Channel, Guid? GroupId);
