// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// What an alert is now.
/// </summary>
/// <param name="Status">The status of the alert.</param>
/// <param name="AssignmentGroupId">The assignment group that holds the alert.</param>
/// <param name="AssignedUserId">The user assigned to the alert, or <see langword="null"/> when nobody is.</param>
/// <param name="Superseded"><see langword="true"/> when the alert holds another run number than the one that asked. The other values are then those of the newer run.</param>
public sealed record AlertStateV1(AlertStatus Status, Guid AssignmentGroupId, Guid? AssignedUserId, bool Superseded);
