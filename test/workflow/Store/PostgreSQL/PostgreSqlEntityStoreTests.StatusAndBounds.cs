// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlEntityStoreTests
{
	/// <summary>
	/// Polls <c>pg_locks</c> until a non-granted (waiting) lock appears, or a timeout elapses.
	/// </summary>
	/// <remarks>
	/// The deterministic alternative to a hopeful <c>Task.Delay</c> before asserting a concurrent call is
	/// genuinely blocked, not just slow — the test container has no other concurrent activity, so any waiting
	/// lock observed here is the one the test itself provoked.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EntityReads_WithAStatusThatIsNotJson_DoNotRaise_AndNeverTreatTheEntityAsEmpty()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertEntityAsync("@broken@1", """{"entityExists":true,"lockedBy":"a"b"}""", ct).ConfigureAwait(true);
		await InsertEntityAsync("@broken@2", """{"entityExists":true,"backlogQueueSize":\u0000""", ct).ConfigureAwait(true);
		await InsertEntityAsync("@fine@1", """{"entityExists":true}""", ct).ConfigureAwait(true);

		Assert.Null(await Entities.GetEntityAsync("@broken@1", includeState: false, ct).ConfigureAwait(true));
		WorkflowEntityQueryResult listed = await Entities.QueryEntitiesAsync(new WorkflowEntityQuery(), ct).ConfigureAwait(true);
		Assert.Equal(["@fine@1"], listed.Entities.Select(entity => entity.InstanceId));

		EntityCleanupResult candidates = await Entities.ListEntitiesForCleanupAsync(
			new EntityCleanupRequest { ReleaseOrphanedLocks = true, RemoveEmptyEntities = true }, ct).ConfigureAwait(true);
		Assert.Empty(candidates.EmptyEntityInstanceIds);

		EntityCleanupApplyResult applied = await Entities.ApplyEntityCleanupAsync(
			new EntityCleanupApplyRequest { InstanceIds = ["@broken@1", "@broken@2"] }, ct).ConfigureAwait(true);
		Assert.Empty(applied.DeletedInstanceIds);
	}

	[Theory]
	[InlineData("""{"before":[1],"entityExists":true,"lockedBy":"owner","backlogQueueSize":3,"after":{"x":1}}""")]
	[InlineData("""{ "entityExists" : true, "lockedBy" : "owner", "backlogQueueSize" : 3 }""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_ReadsTheFieldsOfTheStatus_WhateverElseItHolds(string customStatus)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertEntityAsync("@counter@extra", customStatus, ct).ConfigureAwait(true);

		WorkflowEntityMetadata? entity = await Entities.GetEntityAsync("@counter@extra", includeState: false, ct).ConfigureAwait(true);

		Assert.NotNull(entity);
		Assert.Equal("owner", entity.LockedBy);
		Assert.Equal(3, entity.BacklogQueueSize);
	}

	[Theory]
	[InlineData("""{"nested":{"entityExists":true}}""")]
	[InlineData("""{"entityExists":"true"}""")]
	[InlineData("""["entityExists",true]""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_WithTheTokenAnywhereButAsItsOwnBooleanField_IsNotAnEntity(string customStatus)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertEntityAsync("@counter@decoy", customStatus, ct).ConfigureAwait(true);

		Assert.Null(await Entities.GetEntityAsync("@counter@decoy", includeState: false, ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListEntitiesForCleanup_PastOnePage_ReportsEveryCandidate_AndAQueryPageStaysBounded()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertEntitiesAsync("@empty@", "{}", 1005, ct).ConfigureAwait(true);
		await InsertEntitiesAsync("@full@", """{"entityExists":true}""", 1005, ct).ConfigureAwait(true);

		EntityCleanupResult candidates = await Entities.ListEntitiesForCleanupAsync(
			new EntityCleanupRequest { ReleaseOrphanedLocks = false, RemoveEmptyEntities = true }, ct).ConfigureAwait(true);
		Assert.Equal(1005, candidates.EmptyEntityInstanceIds.Distinct(StringComparer.Ordinal).Count());

		WorkflowEntityQueryResult page = await Entities.QueryEntitiesAsync(new WorkflowEntityQuery { PageSize = int.MaxValue }, ct).ConfigureAwait(true);
		Assert.Equal(1000, page.Entities.Count);
		Assert.NotNull(page.ContinuationToken);
	}

	[Theory]
	[InlineData("", 100L)]
	[InlineData(", p_limit => NULL", 100L)]
	[InlineData(", p_limit => 0", 1L)]
	[InlineData(", p_limit => 5000", 1000L)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListEntitiesForCleanupFunction_IsBounded(string limit, long expected)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertEntitiesAsync("@empty@", "{}", 1005, ct).ConfigureAwait(true);

		Assert.Equal(expected, await CountAsync($"workflow.fn_list_entities_for_cleanup(@hub, p_remove_empty_entities => TRUE{limit})", ct).ConfigureAwait(true));
	}

	[Theory]
	[InlineData("workflow.fn_query_entities(@hub, p_page_size => NULL)", 100L)]
	[InlineData("workflow.fn_query_entities(@hub, p_page_size => -1)", 1L)]
	[InlineData("workflow.fn_query_entities(@hub, p_page_size => 5000)", 1000L)]
	[InlineData("workflow.fn_list_entity_backlog(@hub, '@full@1', NULL)", 50L)]
	[InlineData("workflow.fn_list_entity_backlog(@hub, '@full@1', -1)", 1L)]
	[InlineData("workflow.fn_list_entity_backlog(@hub, '@full@1', 5000)", 1000L)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnEntityPage_IsBounded(string read, long expected)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertEntitiesAsync("@full@", """{"entityExists":true}""", 1005, ct).ConfigureAwait(true);
		await ExecuteAsync(
			"INSERT INTO workflow.messages (hub, target_instance_id, payload) SELECT @hub, '@full@1', 'p' FROM generate_series(1, 1005)",
			ct).ConfigureAwait(true);

		Assert.Equal(expected, await CountAsync(read, ct).ConfigureAwait(true));
	}
}
