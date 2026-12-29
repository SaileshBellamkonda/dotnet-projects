// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Chat;

/// <summary>The answer to a decision made in a chat service.</summary>
/// <param name="Outcome">What became of the decision.</param>
/// <param name="Approval">
/// The approval as it was read before the decision, or <see langword="null"/> when the user may not be shown it: a
/// refusal never carries one.
/// </param>
internal sealed record WorkflowChatDecision(WorkflowChatDecisionOutcome Outcome, WorkflowApproval? Approval = null);
