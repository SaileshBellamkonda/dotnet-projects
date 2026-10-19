// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>Proves <see cref="WorkflowStatusExtensions.IsTerminal(WorkflowStatus)"/> classifies every status correctly.</summary>
public sealed class WorkflowStatusExtensionsTests
{
	[Theory]
	[InlineData(WorkflowStatus.Completed, true)]
	[InlineData(WorkflowStatus.Failed, true)]
	[InlineData(WorkflowStatus.Canceled, true)]
	[InlineData(WorkflowStatus.Terminated, true)]
	[InlineData(WorkflowStatus.Running, false)]
	[InlineData(WorkflowStatus.Pending, false)]
	[InlineData(WorkflowStatus.Suspended, false)]
	[InlineData(WorkflowStatus.ContinuedAsNew, false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IsTerminal_EveryStatus_ClassifiesAsExpected(WorkflowStatus status, bool expected)
		=> Assert.Equal(expected, status.IsTerminal());
}
