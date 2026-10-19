// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Pins the shape of the change feed facet: the one member, the kinds a signal can have, and which signals a filter lets
/// through.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowChangeFeedContractTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IWorkflowChangeFeed_HasOneMember_WatchAsync_ReturningAnAsyncSequenceOfChanges()
	{
		MethodInfo method = Assert.Single(typeof(IWorkflowChangeFeed).GetMethods());

		Assert.Equal(nameof(IWorkflowChangeFeed.WatchAsync), method.Name);
		Assert.Equal(typeof(IAsyncEnumerable<WorkflowChange>), method.ReturnType);
		ParameterInfo[] parameters = method.GetParameters();
		Assert.Equal(typeof(WorkflowChangeFilter), parameters[0].ParameterType);
		Assert.Equal(typeof(CancellationToken), parameters[1].ParameterType);
		Assert.True(parameters[1].IsOptional);
		Assert.Empty(typeof(IWorkflowChangeFeed).GetProperties());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowChangeKind_NamesExactlyTheSignalsTheDatabaseWrites_AndResyncRequiredIsTheDefault()
	{
		// The names of the changes are what the store's notifications and the REST events carry: renaming one is a wire break.
		string[] names = [.. Enum.GetNames<WorkflowChangeKind>()];

		Assert.Equal(["ResyncRequired", "Created", "Checkpointed", "StepClaimed", "StepCompleted", "StepAbandoned", "ApprovalResolved"], names);
		Assert.Equal(WorkflowChangeKind.ResyncRequired, default);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Resync_NamesNoInstance()
	{
		Assert.Equal(WorkflowChangeKind.ResyncRequired, WorkflowChange.Resync.Kind);
		Assert.Equal(string.Empty, WorkflowChange.Resync.InstanceId);
		Assert.Equal(string.Empty, WorkflowChange.Resync.ExecutionId);
		Assert.Same(WorkflowChange.Resync, WorkflowChange.Resync);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowChange_ComparesByValue()
	{
		WorkflowChange first = new() { InstanceId = "a", ExecutionId = "e", Kind = WorkflowChangeKind.Created };
		WorkflowChange same = new() { InstanceId = "a", ExecutionId = "e", Kind = WorkflowChangeKind.Created };

		Assert.Equal(first, same);
		Assert.Equal(first.GetHashCode(), same.GetHashCode());
		Assert.NotEqual(first, first with { Kind = WorkflowChangeKind.Checkpointed });
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Matches_WithoutAnInstance_LetsEveryChangeThrough()
	{
		WorkflowChangeFilter filter = new();

		Assert.Null(filter.InstanceId);
		Assert.True(filter.Matches(new WorkflowChange { InstanceId = "a", ExecutionId = "e", Kind = WorkflowChangeKind.StepClaimed }));
		Assert.True(filter.Matches(new WorkflowChange { InstanceId = "b", ExecutionId = "e", Kind = WorkflowChangeKind.Created }));
	}

	[Theory]
	[InlineData("a", "a", true)]
	[InlineData("a", "b", false)]
	[InlineData("a", "A", false)]
	[InlineData("a", "a ", false)]
	[InlineData("a", "", false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Matches_WithAnInstance_LetsThroughOnlyThatInstanceByOrdinalComparison(string watched, string changed, bool expected)
	{
		WorkflowChangeFilter filter = new() { InstanceId = watched };

		Assert.Equal(expected, filter.Matches(new WorkflowChange { InstanceId = changed, ExecutionId = "e", Kind = WorkflowChangeKind.Checkpointed }));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Matches_AResync_IsNeverHidden()
	{
		Assert.True(new WorkflowChangeFilter { InstanceId = "a" }.Matches(WorkflowChange.Resync));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Matches_WithoutAChange_Throws()
	{
		Assert.Throws<ArgumentNullException>(() => new WorkflowChangeFilter().Matches(null!));
	}
}
