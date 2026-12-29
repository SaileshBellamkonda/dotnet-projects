// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// One escalation level that applies to an alert.
/// </summary>
/// <param name="MatrixId">The id of the escalation matrix entry.</param>
/// <param name="Level">The level number of the entry.</param>
/// <param name="DelaySeconds">How long the run waits before it acts on the level, in seconds.</param>
/// <param name="Action">Whether the level notifies or hands the alert to another group.</param>
/// <param name="TargetUserId">The user to notify, or <see langword="null"/>.</param>
/// <param name="TargetGroupId">The group to notify or to hand over to, or <see langword="null"/>.</param>
/// <param name="TargetOnCall"><see langword="true"/> when the person on call is notified.</param>
/// <param name="Channel">The channel to notify on, or <see langword="null"/> for a level that hands over.</param>
public sealed record EscalationLevelV1(Guid MatrixId, int Level, int DelaySeconds, EscalationAction Action, Guid? TargetUserId, Guid? TargetGroupId, bool TargetOnCall, NotificationType? Channel);
