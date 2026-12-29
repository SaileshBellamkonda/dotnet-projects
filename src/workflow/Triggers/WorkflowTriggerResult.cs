// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers;

/// <summary>The result of handling a message.</summary>
/// <param name="Outcome">What became of the message.</param>
/// <param name="Reason">
/// The reason code of a rejected message, one of <see cref="WorkflowTriggerReasons"/>; otherwise <see langword="null"/>.
/// </param>
public sealed record WorkflowTriggerResult(WorkflowTriggerOutcome Outcome, string? Reason = null);
