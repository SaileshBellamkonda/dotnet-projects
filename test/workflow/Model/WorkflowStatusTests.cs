// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Pins <see cref="WorkflowStatus"/>'s member spellings and order: the status <c>CHECK</c> constraints of the PostgreSQL
/// schema (<c>database/postgresql/workflow.pgsql</c>) allow these exact names, so this test must survive any refactor
/// completely unmodified.
/// </summary>
public sealed class WorkflowStatusTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void MemberNames_AreExactlyThePinnedSet()
	{
		string[] expected = ["Running", "Completed", "ContinuedAsNew", "Failed", "Canceled", "Terminated", "Pending", "Suspended"];

		Assert.Equal(expected, Enum.GetNames<WorkflowStatus>());
	}
}
