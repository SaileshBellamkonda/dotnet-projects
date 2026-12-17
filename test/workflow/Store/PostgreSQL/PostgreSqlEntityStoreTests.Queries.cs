// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlEntityStoreTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_ExistingEntity_ReturnsMetadata_AndWithholdsStateUnlessAsked()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(instanceId, state: """{"value":7}""", exists: true).ConfigureAwait(true);

		WorkflowEntityMetadata? withoutState = await Entities.GetEntityAsync(instanceId, includeState: false, ct).ConfigureAwait(true);
		WorkflowEntityMetadata? withState = await Entities.GetEntityAsync(instanceId, includeState: true, ct).ConfigureAwait(true);

		Assert.NotNull(withoutState);
		Assert.Equal(instanceId, withoutState.InstanceId);
		Assert.Null(withoutState.State);

		Assert.NotNull(withState);
		Assert.Equal("""{"value":7}""", withState.State);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_KeyContainingTheSeparator_RoundTrips()
	{
		// A key containing the separator is an explicit requirement. It works only because the id is split on the
		// FIRST '@' after the prefix, and because nothing between here and the database re-parses it.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = EntityInstanceId.Format("counter", $"tenant@{Guid.NewGuid():N}");
		await SeedEntityAsync(instanceId, state: """{"value":1}""", exists: true).ConfigureAwait(true);

		WorkflowEntityMetadata? entity = await Entities.GetEntityAsync(instanceId, includeState: true, ct).ConfigureAwait(true);

		Assert.NotNull(entity);
		Assert.Equal(instanceId, entity.InstanceId);
		Assert.True(EntityInstanceId.TryParse(entity.InstanceId, out string? name, out string? key));
		Assert.Equal("counter", name);
		Assert.StartsWith("tenant@", key, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_WithoutTheExistsToken_ReturnsNull_SoExistenceIsDecidedInSql()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(instanceId, state: null, exists: false).ConfigureAwait(true);

		Assert.Null(await Entities.GetEntityAsync(instanceId, includeState: true, ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_OrdinaryWorkflowInstance_ReturnsNull()
	{
		// An instance id with no second '@' is a workflow by the generated column's own rule, even carrying the
		// exists token — so the entity facet must not see it.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = $"@notanentity-{Guid.NewGuid():N}";
		await SeedEntityAsync(instanceId, state: """{"value":1}""", exists: true).ConfigureAwait(true);

		Assert.Null(await Entities.GetEntityAsync(instanceId, includeState: true, ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryEntities_FiltersByPrefix_AndPagesStablyAcrossPages()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string prefix = $"{EntityInstanceId.SEPARATOR}cart{Guid.NewGuid():N}{EntityInstanceId.SEPARATOR}";
		List<string> seeded = [];
		for (int i = 0; i < 5; i++)
		{
			string id = prefix + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
			seeded.Add(id);
			await SeedEntityAsync(id, state: """{"v":1}""", exists: true).ConfigureAwait(true);
		}

		// One unrelated entity that must never appear under the prefix.
		await SeedEntityAsync(EntityInstanceId.Format("other", Guid.NewGuid().ToString("N")), state: """{"v":1}""", exists: true).ConfigureAwait(true);

		List<string> paged = [];
		string? token = null;
		do
		{
			WorkflowEntityQueryResult page = await Entities.QueryEntitiesAsync(
				new WorkflowEntityQuery { InstanceIdStartsWith = prefix, PageSize = 2, ContinuationToken = token },
				ct).ConfigureAwait(true);

			paged.AddRange(page.Entities.Select(e => e.InstanceId));
			token = page.ContinuationToken;
		}
		while (token is not null);

		Assert.Equal(seeded.Order(StringComparer.Ordinal), paged);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryEntities_PrefixContainingAnUnderscore_IsNotTreatedAsAWildcard()
	{
		// The reason this routine uses STARTS_WITH rather than LIKE: '_' is a single-character wildcard in LIKE,
		// and entity names very commonly contain one.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string discriminator = Guid.NewGuid().ToString("N");
		string wanted = EntityInstanceId.Format($"order_total{discriminator}", "a");
		string decoy = EntityInstanceId.Format($"orderXtotal{discriminator}", "a");

		await SeedEntityAsync(wanted, state: """{"v":1}""", exists: true).ConfigureAwait(true);
		await SeedEntityAsync(decoy, state: """{"v":1}""", exists: true).ConfigureAwait(true);

		WorkflowEntityQueryResult page = await Entities.QueryEntitiesAsync(
			new WorkflowEntityQuery { InstanceIdStartsWith = $"@order_total{discriminator}@" },
			ct).ConfigureAwait(true);

		Assert.Equal([wanted], page.Entities.Select(e => e.InstanceId));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryEntities_ExcludesEntitiesWithoutTheExistsToken()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string prefix = $"{EntityInstanceId.SEPARATOR}mixed{Guid.NewGuid():N}{EntityInstanceId.SEPARATOR}";
		string live = prefix + "live";
		string gone = prefix + "gone";

		await SeedEntityAsync(live, state: """{"v":1}""", exists: true).ConfigureAwait(true);
		await SeedEntityAsync(gone, state: null, exists: false).ConfigureAwait(true);

		WorkflowEntityQueryResult page = await Entities.QueryEntitiesAsync(
			new WorkflowEntityQuery { InstanceIdStartsWith = prefix },
			ct).ConfigureAwait(true);

		Assert.Equal([live], page.Entities.Select(e => e.InstanceId));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_Locked_ReportsTheHolderAndBacklog()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(instanceId, state: """{"value":1}""", exists: true, lockedBy: "@caller@1", backlog: 3).ConfigureAwait(true);

		WorkflowEntityMetadata? entity = await Entities.GetEntityAsync(instanceId, includeState: false, ct).ConfigureAwait(true);

		Assert.NotNull(entity);
		Assert.Equal("@caller@1", entity.LockedBy);
		Assert.Equal(3, entity.BacklogQueueSize);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_Unlocked_ReportsNoHolderAndZeroBacklog()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(instanceId, state: """{"value":1}""", exists: true).ConfigureAwait(true);

		WorkflowEntityMetadata? entity = await Entities.GetEntityAsync(instanceId, includeState: false, ct).ConfigureAwait(true);

		Assert.NotNull(entity);
		Assert.Null(entity.LockedBy);
		Assert.Equal(0, entity.BacklogQueueSize);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryEntities_LockedOnlyFilter_NarrowsToLockedOrUnlockedOnly()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string prefix = $"{EntityInstanceId.SEPARATOR}mix{Guid.NewGuid():N}{EntityInstanceId.SEPARATOR}";
		string locked = prefix + "locked";
		string unlocked = prefix + "unlocked";

		await SeedEntityAsync(locked, state: """{"v":1}""", exists: true, lockedBy: "@caller@1").ConfigureAwait(true);
		await SeedEntityAsync(unlocked, state: """{"v":1}""", exists: true).ConfigureAwait(true);

		WorkflowEntityQueryResult lockedOnly = await Entities.QueryEntitiesAsync(
			new WorkflowEntityQuery { InstanceIdStartsWith = prefix, LockedOnly = true },
			ct).ConfigureAwait(true);
		Assert.Equal([locked], lockedOnly.Entities.Select(e => e.InstanceId));

		WorkflowEntityQueryResult unlockedOnly = await Entities.QueryEntitiesAsync(
			new WorkflowEntityQuery { InstanceIdStartsWith = prefix, LockedOnly = false },
			ct).ConfigureAwait(true);
		Assert.Equal([unlocked], unlockedOnly.Entities.Select(e => e.InstanceId));

		WorkflowEntityQueryResult both = await Entities.QueryEntitiesAsync(
			new WorkflowEntityQuery { InstanceIdStartsWith = prefix, LockedOnly = null },
			ct).ConfigureAwait(true);
		Assert.Equal([locked, unlocked], both.Entities.Select(e => e.InstanceId).Order(StringComparer.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryEntities_TamperedContinuationToken_ThrowsTheStoresOwnExceptionType()
	{
		// A token arrives from outside the process, so a mangled one is an input error rather than a bug — and it
		// must not surface as a raw FormatException from the codec.
		CancellationToken ct = TestContext.Current.CancellationToken;

		await Assert.ThrowsAsync<WorkflowStoreException>(
			() => Entities.QueryEntitiesAsync(new WorkflowEntityQuery { ContinuationToken = "!!!not-base64!!!" }, ct)).ConfigureAwait(true);
	}
}
