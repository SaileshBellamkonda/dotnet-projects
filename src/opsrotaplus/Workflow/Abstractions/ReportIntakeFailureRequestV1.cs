// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// The input of the step that tells the operators about a delivery that was not applied.
/// </summary>
/// <param name="Hook">The hook the delivery arrived on.</param>
/// <param name="Reason">Why it was not applied.</param>
/// <param name="Day">
/// The UTC day of the failure, which is part of the dedup key of the failure alert. The run takes it from its own time, so
/// that a repeated or late attempt of the step keeps the key.
/// </param>
public sealed record ReportIntakeFailureRequestV1(string Hook, IntakeFailureReasonV1 Reason, DateOnly Day);
