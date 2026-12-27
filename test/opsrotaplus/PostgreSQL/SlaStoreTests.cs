// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves what <see cref="IOpsRotaPlusSlaStore"/> promises. The expectations come from the XML documentation of that
/// interface and its records; the bounds are those of the check constraints of <c>opsrotaplus.sla_targets</c>.
/// </summary>
/// <remarks>Against a real PostgreSQL container, because one active target per group and severity rests on a unique index.</remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="OpsRotaPlusPostgreSqlCollection"/>.</param>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SlaStoreTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	[Theory]
	[InlineData(null)]
	[InlineData("rota")]
	public void AddOpsRotaPlusPostgreSQL_RegistersTheSlaStoreUnderTheServiceKey(string? serviceKey)
	{
		ServiceCollection services = [];
		services.AddSingleton(fixture.DataSource);
		services.AddOpsRotaPlusPostgreSQL(serviceKey);

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.NotNull(provider.GetRequiredKeyedService<IOpsRotaPlusSlaStore>(serviceKey));
	}

	[Fact]
	public async Task CreatedTarget_IsReadBackByGetFindAndList()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusSlaStore store = Store(fixture.DataSource);
		Guid groupId = await GroupAsync(cancellationToken).ConfigureAwait(true);

		Guid id = await store.CreateAsync(Request(groupId, AlertSeverity.Critical, 60, 80), cancellationToken).ConfigureAwait(true);
		Guid inactiveId = await store.CreateAsync(Request(groupId, AlertSeverity.Low, 600, null) with { IsActive = false }, cancellationToken).ConfigureAwait(true);
		SlaTarget? target = await store.GetAsync(id, cancellationToken).ConfigureAwait(true);
		SlaTarget? found = await store.FindActiveAsync(groupId, AlertSeverity.Critical, cancellationToken).ConfigureAwait(true);
		SlaTarget? inactive = await store.FindActiveAsync(groupId, AlertSeverity.Low, cancellationToken).ConfigureAwait(true);
		IReadOnlyList<SlaTarget> ofGroup = await store.ListAsync(groupId, cancellationToken).ConfigureAwait(true);
		IReadOnlyList<SlaTarget> all = await store.ListAsync(cancellationToken: cancellationToken).ConfigureAwait(true);

		Assert.NotNull(target);
		Assert.Equal(groupId, target.AssignmentGroupId);
		Assert.Equal(AlertSeverity.Critical, target.Severity);
		Assert.Equal(60, target.ResolveMinutes);
		Assert.Equal(80, target.WarnPercent);
		Assert.True(target.IsActive);
		Assert.Equal(target, found);
		Assert.Null(inactive);
		Assert.Equal(new[] { id, inactiveId }.Order(), ofGroup.Select(static row => row.Id).Order());
		Assert.Null(ofGroup.Single(row => row.Id == inactiveId).WarnPercent);
		Assert.Contains(all, row => row.Id == id);
		Assert.Null(await store.GetAsync(Guid.NewGuid(), cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task CreateAsync_ConcurrentlyForOneGroupAndSeverity_KeepsOneActiveTarget()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusSlaStore store = Store(fixture.DataSource);
		Guid groupId = await GroupAsync(cancellationToken).ConfigureAwait(true);

		Exception?[] failures = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(
			async () => await Record.ExceptionAsync(() => store.CreateAsync(Request(groupId, AlertSeverity.High, 30, null), cancellationToken)).ConfigureAwait(false),
			cancellationToken))).ConfigureAwait(true);

		Assert.Single(failures, static failure => failure is null);
		Assert.All(failures.Where(static failure => failure is not null), static failure => Assert.IsType<InvalidOperationException>(failure));
		Assert.Single(await store.ListAsync(groupId, cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task UpdateAsync_ChangesOnlyWhatItNames()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusSlaStore store = Store(fixture.DataSource);
		Guid groupId = await GroupAsync(cancellationToken).ConfigureAwait(true);
		Guid id = await store.CreateAsync(Request(groupId, AlertSeverity.High, 60, 80), cancellationToken).ConfigureAwait(true);

		bool minutes = await store.UpdateAsync(new SlaTargetUpdateRequest { Id = id, ResolveMinutes = 90 }, cancellationToken).ConfigureAwait(true);
		SlaTarget? afterMinutes = await store.GetAsync(id, cancellationToken).ConfigureAwait(true);
		_ = await store.UpdateAsync(new SlaTargetUpdateRequest { Id = id, ClearWarnPercent = true, IsActive = false }, cancellationToken).ConfigureAwait(true);
		SlaTarget? afterClear = await store.GetAsync(id, cancellationToken).ConfigureAwait(true);
		bool unknown = await store.UpdateAsync(new SlaTargetUpdateRequest { Id = Guid.NewGuid(), ResolveMinutes = 1 }, cancellationToken).ConfigureAwait(true);

		Assert.True(minutes);
		Assert.Equal(90, afterMinutes?.ResolveMinutes);
		Assert.Equal(80, afterMinutes?.WarnPercent);
		Assert.True(afterMinutes?.IsActive);
		Assert.Equal(90, afterClear?.ResolveMinutes);
		Assert.Null(afterClear?.WarnPercent);
		Assert.False(afterClear?.IsActive);
		Assert.False(unknown);
	}

	[Fact]
	public async Task UpdateAsync_ActivatingASecondTarget_Throws()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusSlaStore store = Store(fixture.DataSource);
		Guid groupId = await GroupAsync(cancellationToken).ConfigureAwait(true);
		_ = await store.CreateAsync(Request(groupId, AlertSeverity.Medium, 60, null), cancellationToken).ConfigureAwait(true);
		Guid second = await store.CreateAsync(Request(groupId, AlertSeverity.Medium, 90, null) with { IsActive = false }, cancellationToken).ConfigureAwait(true);

		await Assert.ThrowsAsync<InvalidOperationException>(() => store.UpdateAsync(new SlaTargetUpdateRequest { Id = second, IsActive = true }, cancellationToken)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(0, null)]
	[InlineData(-1, null)]
	[InlineData(60, 0)]
	[InlineData(60, 100)]
	public async Task ValuesOutOfRange_AreArgumentExceptions(int resolveMinutes, int? warnPercent)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusSlaStore store = Store(fixture.DataSource);
		Guid groupId = await GroupAsync(cancellationToken).ConfigureAwait(true);
		Guid id = await store.CreateAsync(Request(groupId, AlertSeverity.High, 60, 50), cancellationToken).ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<ArgumentException>(() => store.CreateAsync(Request(groupId, AlertSeverity.Low, resolveMinutes, warnPercent), cancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAnyAsync<ArgumentException>(() => store.UpdateAsync(
			new SlaTargetUpdateRequest { Id = id, ResolveMinutes = resolveMinutes, WarnPercent = warnPercent }, cancellationToken)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(1, 1)]
	[InlineData(int.MaxValue, 99)]
	public async Task ValuesAtTheBounds_AreStored(int resolveMinutes, int warnPercent)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusSlaStore store = Store(fixture.DataSource);
		Guid groupId = await GroupAsync(cancellationToken).ConfigureAwait(true);

		Guid id = await store.CreateAsync(Request(groupId, AlertSeverity.High, resolveMinutes, warnPercent), cancellationToken).ConfigureAwait(true);
		SlaTarget? target = await store.GetAsync(id, cancellationToken).ConfigureAwait(true);

		Assert.Equal(resolveMinutes, target?.ResolveMinutes);
		Assert.Equal(warnPercent, target?.WarnPercent);
	}

	[Fact]
	public async Task UpdateAsync_WithAWarnPercentAndItsClearFlag_Throws()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		await Assert.ThrowsAsync<ArgumentException>(() => Store(fixture.DataSource).UpdateAsync(
			new SlaTargetUpdateRequest { Id = Guid.NewGuid(), WarnPercent = 50, ClearWarnPercent = true }, cancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	public async Task DeleteAsync_RemovesTheTargetOnce()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusSlaStore store = Store(fixture.DataSource);
		Guid groupId = await GroupAsync(cancellationToken).ConfigureAwait(true);
		Guid id = await store.CreateAsync(Request(groupId, AlertSeverity.High, 60, null), cancellationToken).ConfigureAwait(true);

		bool first = await store.DeleteAsync(id, cancellationToken).ConfigureAwait(true);
		bool second = await store.DeleteAsync(id, cancellationToken).ConfigureAwait(true);

		Assert.True(first);
		Assert.False(second);
		Assert.Null(await store.GetAsync(id, cancellationToken).ConfigureAwait(true));
	}

	// The actor is core.get_actor(): with no app.user setting it is the application name of the connection.
	[Fact]
	public async Task ActorColumns_NameWhoCreatedAndWhoChanged()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		NpgsqlDataSource creator = DataSourceOf("sla-creator");
		NpgsqlDataSource changer = DataSourceOf("sla-changer");
		await using (creator.ConfigureAwait(true))
		await using (changer.ConfigureAwait(true))
		{
			Guid groupId = await GroupAsync(cancellationToken).ConfigureAwait(true);
			Guid id = await Store(creator).CreateAsync(Request(groupId, AlertSeverity.High, 60, null), cancellationToken).ConfigureAwait(true);
			SlaTarget? created = await Store(creator).GetAsync(id, cancellationToken).ConfigureAwait(true);
			_ = await Store(changer).UpdateAsync(new SlaTargetUpdateRequest { Id = id, ResolveMinutes = 120 }, cancellationToken).ConfigureAwait(true);
			SlaTarget? changed = await Store(changer).GetAsync(id, cancellationToken).ConfigureAwait(true);

			NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT created_by || ',' || updated_by FROM opsrotaplus.sla_targets WHERE id = $1");
			await using (command.ConfigureAwait(true))
			{
				command.Parameters.Add(new NpgsqlParameter { Value = id });
				Assert.Equal("sla-creator,sla-changer", await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(true));
			}

			Assert.Equal(created?.CreatedAt, changed?.CreatedAt);
			Assert.True(changed?.UpdatedAt > created?.UpdatedAt);
		}
	}

	private static OpsRotaPlusSlaStore Store(NpgsqlDataSource dataSource)
		=> new(dataSource);

	private static SlaTargetCreateRequest Request(Guid groupId, AlertSeverity severity, int resolveMinutes, int? warnPercent)
		=> new() { AssignmentGroupId = groupId, Severity = severity, ResolveMinutes = resolveMinutes, WarnPercent = warnPercent };

	private NpgsqlDataSource DataSourceOf(string applicationName)
		=> NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { ApplicationName = applicationName }.ConnectionString);

	private Task<Guid> GroupAsync(CancellationToken cancellationToken)
		=> new AlertSeed(fixture).AssignmentGroupAsync(cancellationToken);
}
