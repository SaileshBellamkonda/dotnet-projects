// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// The result of one run of the escalation.
/// </summary>
/// <param name="Outcome">How the run ended.</param>
/// <param name="Level">The level number reached last, or zero when no level was reached.</param>
/// <param name="Repeat">The pass through the levels that was reached last, starting at zero.</param>
/// <param name="Notified">How many pages were sent to the recipients of levels.</param>
internal sealed record EscalationResultV1(EscalationOutcomeV1 Outcome, int Level, int Repeat, int Notified) : BaseResult;
