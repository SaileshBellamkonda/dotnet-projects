// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// An automation workflow that a matching rule starts.
/// </summary>
/// <param name="RuleId">The id of the automation rule.</param>
/// <param name="WorkflowName">The name of the workflow to start. It is one of the allowed workflows.</param>
/// <param name="WorkflowVersion">The version of the workflow, or <see langword="null"/> when the rule names none.</param>
/// <param name="Input">The input the rule configures, with addresses and numbers masked, or <see langword="null"/>. It never holds the alert data.</param>
public sealed record AutomationMatchV1(Guid RuleId, string WorkflowName, string? WorkflowVersion, MaskedJson? Input);
