// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves what <see cref="IOpsRotaPlusAlertQueries"/> promises about listing alerts and reading one with its history.
/// Each expectation comes from the XML documentation of that interface and of <see cref="AlertQuery"/>.
/// </summary>
/// <remarks>Each test filters by assignment groups of its own, because the database is shared.</remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="OpsRotaPlusPostgreSqlCollection"/>.</param>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is a fixed literal of this class.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AlertQueriesTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	[Fact]
	public async Task ListAsync_InPages_ReturnsEachAlertOnceNewestFirst()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		List<Guid> opened = [];
		for (int i = 0; i < 5; i++)
		{
			opened.Add(await OpenAsync(seed, groupId, AlertSeverity.High, cancellationToken).ConfigureAwait(true));
		}

		// Two alerts of one moment, so that the page break falls between equal times.
		await ExecuteAsync(
			$"UPDATE opsrotaplus.alerts SET created_at = (SELECT created_at FROM opsrotaplus.alerts WHERE id = '{opened[2]}') WHERE id = '{opened[3]}'",
			cancellationToken).ConfigureAwait(true);

		AlertQuery query = new() { AssignmentGroupId = groupId, PageSize = 2 };
		List<Alert> listed = [];
		List<int> pageSizes = [];
		do
		{
			AlertPage page = await QueriesOf(seed).ListAsync(query, cancellationToken).ConfigureAwait(true);
			listed.AddRange(page.Alerts);
			pageSizes.Add(page.Alerts.Count);
			query = query with { ContinuationToken = page.ContinuationToken };
		}
		while (query.ContinuationToken is not null);

		Assert.Equal([2, 2, 1], pageSizes);
		Assert.Equal(opened.Order(), listed.Select(static alert => alert.Id).Order());
		Assert.Equal(listed.OrderByDescending(static alert => alert.OpenedAt).Select(static alert => alert.OpenedAt), listed.Select(static alert => alert.OpenedAt));
		Assert.Equal(opened[4], listed[0].Id);
		Assert.Equal(opened[0], listed[^1].Id);
	}

	[Fact]
	public async Task ListAsync_WithFilters_ReturnsTheAlertsThatMatchEveryOne()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		IOpsRotaPlusAlertQueries queries = QueriesOf(seed);
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid low = await OpenAsync(seed, groupId, AlertSeverity.Low, cancellationToken).ConfigureAwait(true);
		Guid high = await OpenAsync(seed, groupId, AlertSeverity.High, cancellationToken).ConfigureAwait(true);
		Guid resolved = await OpenAsync(seed, groupId, AlertSeverity.High, cancellationToken).ConfigureAwait(true);
		_ = await seed.Store.ResolveAsync(resolved, new AlertActor { Name = "queries" }, cancellationToken).ConfigureAwait(true);
		Guid assignee = Guid.NewGuid();
		await ExecuteAsync($"UPDATE opsrotaplus.alerts SET assignee_user_id = '{assignee}' WHERE id = '{low}'", cancellationToken).ConfigureAwait(true);
		DateTime openedHigh = (await seed.Store.GetAsync(high, cancellationToken).ConfigureAwait(true))!.OpenedAt;
		AlertQuery ofGroup = new() { AssignmentGroupId = groupId };

		async Task<IEnumerable<Guid>> ListAsync(AlertQuery query)
			=> (await queries.ListAsync(query, cancellationToken).ConfigureAwait(false)).Alerts.Select(static alert => alert.Id).Order();

		Assert.Equal(new[] { low, high }.Order(), await ListAsync(ofGroup with { Statuses = [AlertStatus.Open, AlertStatus.Acknowledged] }).ConfigureAwait(true));
		Assert.Equal([resolved], await ListAsync(ofGroup with { Statuses = [AlertStatus.Resolved] }).ConfigureAwait(true));
		Assert.Equal([low], await ListAsync(ofGroup with { Severities = [AlertSeverity.Low, AlertSeverity.Critical] }).ConfigureAwait(true));
		Assert.Equal([high], await ListAsync(ofGroup with { Severities = [AlertSeverity.High], Statuses = [AlertStatus.Open] }).ConfigureAwait(true));
		Assert.Equal([low], await ListAsync(new AlertQuery { AssigneeUserId = assignee }).ConfigureAwait(true));
		Assert.Equal([low], await ListAsync(ofGroup with { OpenedBefore = openedHigh }).ConfigureAwait(true));
		Assert.Equal(new[] { high, resolved }.Order(), await ListAsync(ofGroup with { OpenedFrom = openedHigh }).ConfigureAwait(true));
		Assert.Equal(new[] { low, high, resolved }.Order(), await ListAsync(ofGroup with { Statuses = [], Severities = [] }).ConfigureAwait(true));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(AlertQuery.MaxPageSize + 1)]
	public async Task ListAsync_WithAPageSizeOutOfRange_Throws(int pageSize)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
			() => QueriesOf(new AlertSeed(fixture)).ListAsync(new AlertQuery { PageSize = pageSize }, cancellationToken)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("not a token")]
	[InlineData("")]
	[InlineData("AAAA")]
	[InlineData("////////////////////////////////")]
	public async Task ListAsync_WithAForeignContinuationToken_Throws(string token)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		await Assert.ThrowsAsync<ArgumentException>(
			() => QueriesOf(new AlertSeed(fixture)).ListAsync(new AlertQuery { ContinuationToken = token }, cancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	public async Task GetDetailsAsync_ReturnsTheAlertWithItsHistoryOldestFirst()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Alert alert = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);
		AlertEvent opened = new() { AlertId = alert.Id, RunNumber = 1, Kind = AlertEventKind.Opened };
		AlertEvent failed = new() { AlertId = alert.Id, RunNumber = 1, Kind = AlertEventKind.DeadlineSourceUnavailable, ActorUserId = Guid.NewGuid(), Detail = "fixed text" };
		await seed.Store.AppendEventAsync(opened, cancellationToken).ConfigureAwait(true);
		await seed.Store.AppendEventAsync(failed, cancellationToken).ConfigureAwait(true);

		AlertDetails? details = await QueriesOf(seed).GetDetailsAsync(alert.Id, cancellationToken).ConfigureAwait(true);

		Assert.NotNull(details);
		Assert.Equal(alert.Id, details.Alert.Id);
		Assert.Equal([opened, failed], details.History.Select(static entry => entry.Event));
		Assert.All(details.History, entry => Assert.Equal(DateTimeKind.Utc, entry.RecordedAt.Kind));
		Assert.True(details.History[0].RecordedAt <= details.History[1].RecordedAt);
	}

	[Fact]
	public async Task GetDetailsAsync_OfAnUnknownAlert_AnswersNothing()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		Assert.Null(await QueriesOf(new AlertSeed(fixture)).GetDetailsAsync(Guid.NewGuid(), cancellationToken).ConfigureAwait(true));
	}

	private static IOpsRotaPlusAlertQueries QueriesOf(AlertSeed seed) => (IOpsRotaPlusAlertQueries)seed.Store;

	private static async Task<Guid> OpenAsync(AlertSeed seed, Guid groupId, AlertSeverity severity, CancellationToken cancellationToken)
	{
		AlertOpenResult result = await seed.Store.CreateOrGetAsync(
			new AlertOpenRequest { AssignmentGroupId = groupId, DedupKey = $"list-{Guid.NewGuid():N}" },
			severity,
			cancellationToken).ConfigureAwait(false);

		return result.Alert.Id;
	}

	private async Task ExecuteAsync(string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}
}
