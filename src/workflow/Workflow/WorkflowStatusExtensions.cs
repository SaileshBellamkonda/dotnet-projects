// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>Provides <see cref="WorkflowStatus"/> extensions for classifying lifecycle states.</summary>
public static class WorkflowStatusExtensions
{
	/// <summary>Gets whether <paramref name="status"/> is a terminal, no-further-turns status.</summary>
	/// <param name="status">The status to classify.</param>
	/// <returns>
	/// <see langword="true"/> for <see cref="WorkflowStatus.Completed"/>, <see cref="WorkflowStatus.Failed"/>,
	/// <see cref="WorkflowStatus.Canceled"/>, or <see cref="WorkflowStatus.Terminated"/>; otherwise <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// <see cref="WorkflowStatus.ContinuedAsNew"/> is deliberately excluded: the instance is not done, it has a
	/// successor execution. <see cref="WorkflowStatus.Pending"/> and <see cref="WorkflowStatus.Suspended"/> are
	/// excluded for the same reason a purge or a dedupe-replace must not touch either -- both still expect a turn.
	/// </remarks>
	public static bool IsTerminal(this WorkflowStatus status)
		=> status is WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Canceled or WorkflowStatus.Terminated;
}
