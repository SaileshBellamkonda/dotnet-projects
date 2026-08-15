// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Implemented by every step-client proxy layer that can carry a <see cref="StepDeadlineProxy"/>'s per-call
/// abandon token down to the innermost <see cref="StepClientProxy"/>'s <see cref="Engine.StepScheduleOptions.AbandonToken"/>.
/// </summary>
/// <remarks>
/// A <see cref="DispatchProxy"/> method call carries only the interface's own declared parameters, so there is no
/// ordinary parameter this token could ride on without changing the author's interface. <see cref="StepDeadlineProxy"/>
/// instead reaches through this interface — implemented by both <see cref="StepClientProxy"/> and
/// <see cref="RetryStepClientProxy"/> — to set the token on whichever one its target turns out to be, without
/// needing to know or care which.
/// </remarks>
internal interface IStepDeadlineTarget
{
	/// <summary>Gets or sets the token this call's <see cref="StepDeadlineProxy"/> abandons its wait with, or <see langword="null"/> when no deadline wraps this call.</summary>
	CancellationToken? DeadlineAbandonToken { get; set; }
}
