// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves what <see cref="IOpsRotaPlusAlertIntakeStore"/> promises about finding and updating the alerts of a dedup key.
/// Each expectation comes from the XML documentation of that interface.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="OpsRotaPlusPostgreSqlCollection"/>.</param>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is a fixed literal of this class.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AlertIntakeStoreTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	private static readonly AlertActor _actor = new() { Name = "intake" };

	[Fact]
	public async Task FindOpenAsync_AnswersTheAlertInEveryUnresolvedState()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		IOpsRotaPlusAlertIntakeStore intake = IntakeOf(seed);
		Alert alert = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);

		Alert? open = await intake.FindOpenAsync(alert.DedupKey, cancellationToken).ConfigureAwait(true);
		_ = await seed.Store.MarkUnacknowledgedAsync(alert.Id, 1, cancellationToken).ConfigureAwait(true);
		Alert? unacknowledged = await intake.FindOpenAsync(alert.DedupKey, cancellationToken).ConfigureAwait(true);
		_ = await seed.Store.AcknowledgeAsync(alert.Id, _actor, cancellationToken).ConfigureAwait(true);
		Alert? acknowledged = await intake.FindOpenAsync(alert.DedupKey, cancellationToken).ConfigureAwait(true);

		Assert.Equal(alert.Id, open?.Id);
		Assert.Equal(AlertStatus.Unacknowledged, unacknowledged?.Status);
		Assert.Equal(AlertStatus.Acknowledged, acknowledged?.Status);
	}

	[Fact]
	public async Task FindOpenAsync_WithoutAnUnresolvedAlert_AnswersNothingAndCreatesNothing()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		IOpsRotaPlusAlertIntakeStore intake = IntakeOf(seed);
		Alert alert = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);
		_ = await seed.Store.ResolveAsync(alert.Id, _actor, cancellationToken).ConfigureAwait(true);
		string unknown = $"unknown-{Guid.NewGuid():N}";

		Assert.Null(await intake.FindOpenAsync(alert.DedupKey, cancellationToken).ConfigureAwait(true));
		Assert.Null(await intake.FindOpenAsync(unknown, cancellationToken).ConfigureAwait(true));

		Assert.Equal(1L, await CountAsync(alert.DedupKey, cancellationToken).ConfigureAwait(true));
		Assert.Equal(0L, await CountAsync(unknown, cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task FindLastResolvedAsync_AnswersTheLatestResolvedAlertOfTheKey()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		IOpsRotaPlusAlertIntakeStore intake = IntakeOf(seed);
		Alert first = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);
		AlertOpenRequest again = new() { AssignmentGroupId = first.AssignmentGroupId, DedupKey = first.DedupKey };

		Alert? beforeAnyResolve = await intake.FindLastResolvedAsync(first.DedupKey, cancellationToken).ConfigureAwait(true);
		_ = await seed.Store.ResolveAsync(first.Id, _actor, cancellationToken).ConfigureAwait(true);
		Alert second = (await seed.Store.CreateOrGetAsync(again, AlertSeverity.High, cancellationToken).ConfigureAwait(true)).Alert;
		_ = await seed.Store.ResolveAsync(second.Id, _actor, cancellationToken).ConfigureAwait(true);
		_ = await seed.Store.CreateOrGetAsync(again, AlertSeverity.High, cancellationToken).ConfigureAwait(true);
		Alert? last = await intake.FindLastResolvedAsync(first.DedupKey, cancellationToken).ConfigureAwait(true);

		Assert.Null(beforeAnyResolve);
		Assert.Equal(second.Id, last?.Id);
		Assert.Equal("intake", last?.ResolvedBy?.Name);
	}

	[Fact]
	public async Task UpdateDataAsync_WithTheStoredData_ReplacesItAndRepeats()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		IOpsRotaPlusAlertIntakeStore intake = IntakeOf(seed);
		Alert alert = await AlertWithDataAsync(seed, new JsonObject { ["host"] = "a", ["count"] = 1 }, cancellationToken).ConfigureAwait(true);
		// The same values in another order are the same data.
		JsonObject expected = new() { ["count"] = 1, ["host"] = "a" };
		JsonObject data = new() { ["host"] = "a", ["count"] = 2 };

		bool updated = await intake.UpdateDataAsync(alert.Id, expected, data, cancellationToken).ConfigureAwait(true);
		bool repeated = await intake.UpdateDataAsync(alert.Id, expected, data, cancellationToken).ConfigureAwait(true);
		Alert? stored = await seed.Store.GetAsync(alert.Id, cancellationToken).ConfigureAwait(true);

		Assert.True(updated);
		Assert.True(repeated);
		Assert.True(JsonNode.DeepEquals(data, stored?.Data));
	}

	[Fact]
	public async Task UpdateDataAsync_WithStaleDataOrNoUnresolvedAlert_ChangesNothing()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		IOpsRotaPlusAlertIntakeStore intake = IntakeOf(seed);
		JsonObject original = new() { ["count"] = 1 };
		Alert alert = await AlertWithDataAsync(seed, original, cancellationToken).ConfigureAwait(true);
		JsonObject data = new() { ["count"] = 2 };

		bool stale = await intake.UpdateDataAsync(alert.Id, new JsonObject { ["count"] = 0 }, data, cancellationToken).ConfigureAwait(true);
		bool unknown = await intake.UpdateDataAsync(Guid.NewGuid(), original, data, cancellationToken).ConfigureAwait(true);
		_ = await seed.Store.ResolveAsync(alert.Id, _actor, cancellationToken).ConfigureAwait(true);
		bool resolved = await intake.UpdateDataAsync(alert.Id, original, data, cancellationToken).ConfigureAwait(true);
		Alert? stored = await seed.Store.GetAsync(alert.Id, cancellationToken).ConfigureAwait(true);

		Assert.False(stale);
		Assert.False(unknown);
		Assert.False(resolved);
		Assert.True(JsonNode.DeepEquals(original, stored?.Data));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(513)]
	public async Task FindMembers_WithADedupKeyOfTheWrongLength_Throw(int length)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		IOpsRotaPlusAlertIntakeStore intake = IntakeOf(new AlertSeed(fixture));
		string key = new('k', length);

		await Assert.ThrowsAsync<ArgumentException>(() => intake.FindOpenAsync(key, cancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentException>(() => intake.FindLastResolvedAsync(key, cancellationToken)).ConfigureAwait(true);
	}

	private static IOpsRotaPlusAlertIntakeStore IntakeOf(AlertSeed seed) => (IOpsRotaPlusAlertIntakeStore)seed.Store;

	private static async Task<Alert> AlertWithDataAsync(AlertSeed seed, JsonObject data, CancellationToken cancellationToken)
	{
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(false);
		AlertOpenResult result = await seed.Store.CreateOrGetAsync(
			new AlertOpenRequest { AssignmentGroupId = groupId, DedupKey = $"data-{Guid.NewGuid():N}", Data = data },
			AlertSeverity.High,
			cancellationToken).ConfigureAwait(false);

		return result.Alert;
	}

	private async Task<object?> CountAsync(string dedupKey, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT count(*) FROM opsrotaplus.alerts WHERE dedup_key = @dedup_key");
		await using (command.ConfigureAwait(false))
		{
			command.Parameters.AddWithValue("@dedup_key", dedupKey);

			return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
		}
	}
}
