// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves what <see cref="IOpsRotaPlusAlertStore"/> promises about alerts, run numbers, deadline state, notification
/// claims, automation rule claims and history. Each expectation comes from the XML documentation of that interface.
/// </summary>
/// <remarks>
/// Against a real PostgreSQL container, because the promises rest on unique indexes and single conditional statements.
/// Every test opens alerts with its own dedup keys, so the tests do not interfere with each other.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="OpsRotaPlusPostgreSqlCollection"/>.</param>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AlertStoreTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	private const int CONCURRENT_CALLS = 8;

	private static readonly AlertActor _firstActor = new() { Name = "first" };

	private static readonly AlertActor _secondActor = new() { Name = "second" };

	[Fact]
	public async Task CreateOrGetAsync_TwiceWithOneDedupKey_KeepsOneAlert()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		IOpsRotaPlusAlertStore store = seed.Store;
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid otherGroupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		string key = $"disk-{Guid.NewGuid():N}";

		AlertOpenResult first = await store.CreateOrGetAsync(
			new AlertOpenRequest { AssignmentGroupId = groupId, DedupKey = key, Data = new JsonObject { ["host"] = "a" }, TicketReference = "T-1" },
			AlertSeverity.Medium,
			cancellationToken).ConfigureAwait(true);
		AlertOpenResult second = await store.CreateOrGetAsync(
			new AlertOpenRequest { AssignmentGroupId = otherGroupId, DedupKey = key, Data = new JsonObject { ["host"] = "b" }, TicketReference = "T-2" },
			AlertSeverity.Critical,
			cancellationToken).ConfigureAwait(true);

		Assert.True(first.Created);
		Assert.False(second.Created);
		Assert.False(second.SeverityRaised);
		Assert.Equal(first.Alert.Id, second.Alert.Id);
		Assert.Equal(groupId, second.Alert.AssignmentGroupId);
		Assert.Equal(AlertStatus.Open, second.Alert.Status);
		Assert.Equal(1, second.Alert.RunNumber);
		Assert.Equal(AlertSeverity.Medium, second.Alert.Severity);
		Assert.Equal("T-1", second.Alert.TicketReference);
		Assert.True(JsonNode.DeepEquals(new JsonObject { ["host"] = "a" }, second.Alert.Data));
	}

	[Fact]
	public async Task CreateOrGetAsync_WithANamedSeverity_RaisesAndNeverLowers()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		AlertOpenRequest request = new() { AssignmentGroupId = groupId, DedupKey = $"severity-{Guid.NewGuid():N}", Severity = AlertSeverity.Medium };
		_ = await seed.Store.CreateOrGetAsync(request, AlertSeverity.High, cancellationToken).ConfigureAwait(true);

		AlertOpenResult raised = await seed.Store.CreateOrGetAsync(request with { Severity = AlertSeverity.Critical }, AlertSeverity.High, cancellationToken).ConfigureAwait(true);
		AlertOpenResult lower = await seed.Store.CreateOrGetAsync(request with { Severity = AlertSeverity.Low }, AlertSeverity.High, cancellationToken).ConfigureAwait(true);

		Assert.True(raised.SeverityRaised);
		Assert.Equal(AlertSeverity.Critical, raised.Alert.Severity);
		Assert.False(lower.SeverityRaised);
		Assert.Equal(AlertSeverity.Critical, lower.Alert.Severity);
	}

	[Fact]
	public async Task CreateOrGetAsync_ConcurrentlyWithOneNewKey_OpensOneAlert()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		AlertOpenRequest request = new() { AssignmentGroupId = groupId, DedupKey = $"storm-{Guid.NewGuid():N}" };

		AlertOpenResult[] results = await Task.WhenAll(Enumerable.Range(0, CONCURRENT_CALLS)
			.Select(_ => Task.Run(() => seed.Store.CreateOrGetAsync(request, AlertSeverity.High, cancellationToken), cancellationToken))).ConfigureAwait(true);

		Assert.Single(results, static result => result.Created);
		Assert.Single(results.Select(static result => result.Alert.Id).Distinct());
	}

	[Fact]
	public async Task CreateOrGetAsync_WithAnEmptyDedupKey_Throws()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<ArgumentException>(() => seed.Store.CreateOrGetAsync(
			new AlertOpenRequest { AssignmentGroupId = groupId, DedupKey = string.Empty }, AlertSeverity.High, cancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	public async Task StartNewRunAsync_ConcurrentlyWithOneExpectedNumber_RaisesTheNumberOnce()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Alert alert = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);

		int?[] numbers = await Task.WhenAll(Enumerable.Range(0, CONCURRENT_CALLS)
			.Select(_ => Task.Run(() => seed.Store.StartNewRunAsync(alert.Id, 1, cancellationToken), cancellationToken))).ConfigureAwait(true);
		Alert? stored = await seed.Store.GetAsync(alert.Id, cancellationToken).ConfigureAwait(true);

		Assert.Equal(2, Assert.Single(numbers, static number => number is not null));
		Assert.Equal(2, stored?.RunNumber);
	}

	[Fact]
	public async Task MarkUnacknowledgedAsync_MarksOnlyAnOpenAlertOfThatRun()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Alert open = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);
		Alert acknowledged = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);
		_ = await seed.Store.AcknowledgeAsync(acknowledged.Id, _firstActor, cancellationToken).ConfigureAwait(true);

		Alert? staleRun = await seed.Store.MarkUnacknowledgedAsync(open.Id, 2, cancellationToken).ConfigureAwait(true);
		Alert? marked = await seed.Store.MarkUnacknowledgedAsync(open.Id, 1, cancellationToken).ConfigureAwait(true);
		Alert? kept = await seed.Store.MarkUnacknowledgedAsync(acknowledged.Id, 1, cancellationToken).ConfigureAwait(true);
		int? nextRun = await seed.Store.StartNewRunAsync(open.Id, 1, cancellationToken).ConfigureAwait(true);
		Alert? restarted = await seed.Store.GetAsync(open.Id, cancellationToken).ConfigureAwait(true);

		Assert.Equal(AlertStatus.Open, staleRun?.Status);
		Assert.Equal(AlertStatus.Unacknowledged, marked?.Status);
		Assert.Equal(AlertStatus.Acknowledged, kept?.Status);
		Assert.Equal(2, nextRun);
		Assert.Equal(AlertStatus.Open, restarted?.Status);
	}

	[Fact]
	public async Task AcknowledgeAsync_Twice_KeepsTheFirstActorAndAnswersThePreviousStatus()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Alert alert = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);
		Guid userId = await seed.UserAsync(cancellationToken).ConfigureAwait(true);

		AlertStatus? first = await seed.Store.AcknowledgeAsync(alert.Id, new AlertActor { UserId = userId, Name = "first" }, cancellationToken).ConfigureAwait(true);
		AlertStatus? second = await seed.Store.AcknowledgeAsync(alert.Id, _secondActor, cancellationToken).ConfigureAwait(true);
		AlertStatus? unknown = await seed.Store.AcknowledgeAsync(Guid.NewGuid(), _firstActor, cancellationToken).ConfigureAwait(true);
		Alert? stored = await seed.Store.GetAsync(alert.Id, cancellationToken).ConfigureAwait(true);

		Assert.Equal(AlertStatus.Open, first);
		Assert.Equal(AlertStatus.Acknowledged, second);
		Assert.Null(unknown);
		Assert.Equal(userId, stored?.AcknowledgedBy?.UserId);
		Assert.Equal("first", stored?.AcknowledgedBy?.Name);
		Assert.NotNull(stored?.AcknowledgedAt);
		Assert.Equal(1, stored?.RunNumber);
	}

	[Fact]
	public async Task ResolveAsync_ClosesTheAlertAndFreesTheDedupKey()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Alert alert = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);

		AlertStatus? first = await seed.Store.ResolveAsync(alert.Id, _firstActor, cancellationToken).ConfigureAwait(true);
		AlertStatus? second = await seed.Store.ResolveAsync(alert.Id, _secondActor, cancellationToken).ConfigureAwait(true);
		Alert? resolved = await seed.Store.GetAsync(alert.Id, cancellationToken).ConfigureAwait(true);
		int? newRun = await seed.Store.StartNewRunAsync(alert.Id, 1, cancellationToken).ConfigureAwait(true);
		AlertOpenResult reopened = await seed.Store.CreateOrGetAsync(
			new AlertOpenRequest { AssignmentGroupId = alert.AssignmentGroupId, DedupKey = alert.DedupKey }, AlertSeverity.High, cancellationToken).ConfigureAwait(true);

		Assert.Equal(AlertStatus.Open, first);
		Assert.Equal(AlertStatus.Resolved, second);
		Assert.Equal(AlertStatus.Resolved, resolved?.Status);
		Assert.Equal("first", resolved?.ResolvedBy?.Name);
		Assert.NotNull(resolved?.ResolvedAt);
		Assert.Null(newRun);
		Assert.True(reopened.Created);
		Assert.NotEqual(alert.Id, reopened.Alert.Id);
	}

	[Fact]
	public async Task ReassignAsync_MovesTheAlertAndStartsAFreshRun()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Alert alert = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);
		Guid targetGroupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		_ = await seed.Store.AcknowledgeAsync(alert.Id, _firstActor, cancellationToken).ConfigureAwait(true);

		int? stale = await seed.Store.ReassignAsync(alert.Id, targetGroupId, 7, cancellationToken).ConfigureAwait(true);
		int? number = await seed.Store.ReassignAsync(alert.Id, targetGroupId, 1, cancellationToken).ConfigureAwait(true);
		Alert? stored = await seed.Store.GetAsync(alert.Id, cancellationToken).ConfigureAwait(true);

		Assert.Null(stale);
		Assert.Equal(2, number);
		Assert.Equal(targetGroupId, stored?.AssignmentGroupId);
		Assert.Equal(AlertStatus.Open, stored?.Status);
		Assert.Null(stored?.AcknowledgedAt);
		Assert.Null(stored?.AcknowledgedBy);
		Assert.Null(stored?.AssigneeUserId);
	}

	[Fact]
	public async Task SetTicketReferenceAsync_LinksOnlyAnUnresolvedAlert()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Alert alert = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);

		bool linked = await seed.Store.SetTicketReferenceAsync(alert.Id, "T-9", cancellationToken).ConfigureAwait(true);
		bool again = await seed.Store.SetTicketReferenceAsync(alert.Id, "T-9", cancellationToken).ConfigureAwait(true);
		_ = await seed.Store.ResolveAsync(alert.Id, _firstActor, cancellationToken).ConfigureAwait(true);
		bool afterResolve = await seed.Store.SetTicketReferenceAsync(alert.Id, "T-10", cancellationToken).ConfigureAwait(true);
		Alert? stored = await seed.Store.GetAsync(alert.Id, cancellationToken).ConfigureAwait(true);

		Assert.True(linked);
		Assert.True(again);
		Assert.False(afterResolve);
		Assert.Equal("T-9", stored?.TicketReference);
	}

	[Fact]
	public async Task SaveDeadlineAsync_StoresTheStateForTheCurrentRunOnly()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Alert alert = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);
		AlertDeadline deadline = new()
		{
			ResolveBy = Microseconds(DateTime.UtcNow.AddHours(4)),
			Origin = AlertDeadlineOrigin.SlaTarget,
			OnHoldSince = Microseconds(DateTime.UtcNow),
			HeldSeconds = 90,
			SourceAnsweredAt = Microseconds(DateTime.UtcNow)
		};

		bool stale = await seed.Store.SaveDeadlineAsync(alert.Id, 2, deadline, cancellationToken).ConfigureAwait(true);
		bool saved = await seed.Store.SaveDeadlineAsync(alert.Id, 1, deadline, cancellationToken).ConfigureAwait(true);
		Alert? stored = await seed.Store.GetAsync(alert.Id, cancellationToken).ConfigureAwait(true);

		Assert.False(stale);
		Assert.True(saved);
		Assert.Equal(deadline, stored?.Deadline);
		Assert.Equal(AlertStatus.Open, stored?.Status);
	}

	[Fact]
	public async Task MarkDeadlineWarnedAsync_HoldsTheMarkForTheCurrentRun()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Alert alert = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);
		DateTime deadline = Microseconds(DateTime.UtcNow.AddHours(1));

		bool stale = await seed.Store.MarkDeadlineWarnedAsync(alert.Id, 2, deadline, cancellationToken).ConfigureAwait(true);
		bool marked = await seed.Store.MarkDeadlineWarnedAsync(alert.Id, 1, deadline, cancellationToken).ConfigureAwait(true);
		bool again = await seed.Store.MarkDeadlineWarnedAsync(alert.Id, 1, deadline, cancellationToken).ConfigureAwait(true);
		Alert? stored = await seed.Store.GetAsync(alert.Id, cancellationToken).ConfigureAwait(true);

		Assert.False(stale);
		Assert.True(marked);
		Assert.True(again);
		Assert.Equal(deadline, stored?.DeadlineWarnedFor);
	}

	[Fact]
	public async Task ReopenForDeadlineAsync_ReopensOnceForOneDeadline()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Alert alert = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);
		DateTime deadline = Microseconds(DateTime.UtcNow);

		bool whileOpen = await seed.Store.ReopenForDeadlineAsync(alert.Id, 1, deadline, cancellationToken).ConfigureAwait(true);
		_ = await seed.Store.AcknowledgeAsync(alert.Id, _firstActor, cancellationToken).ConfigureAwait(true);
		bool reopened = await seed.Store.ReopenForDeadlineAsync(alert.Id, 1, deadline, cancellationToken).ConfigureAwait(true);
		bool retried = await seed.Store.ReopenForDeadlineAsync(alert.Id, 1, deadline, cancellationToken).ConfigureAwait(true);
		Alert? open = await seed.Store.GetAsync(alert.Id, cancellationToken).ConfigureAwait(true);
		_ = await seed.Store.AcknowledgeAsync(alert.Id, _secondActor, cancellationToken).ConfigureAwait(true);
		bool afterSecondAcknowledgement = await seed.Store.ReopenForDeadlineAsync(alert.Id, 1, deadline, cancellationToken).ConfigureAwait(true);

		Assert.False(whileOpen);
		Assert.True(reopened);
		Assert.True(retried);
		Assert.Equal(AlertStatus.Open, open?.Status);
		Assert.Null(open?.AcknowledgedBy);
		Assert.Equal(1, open?.RunNumber);
		Assert.Equal(deadline, open?.DeadlineBreachedFor);
		Assert.False(afterSecondAcknowledgement);
	}

	[Fact]
	public async Task ClaimNotificationAsync_AnswersTrueUntilTheNotificationIsMarkedSent()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		AlertNotificationKey key = await NotificationKeyAsync(seed, cancellationToken).ConfigureAwait(true);

		bool first = await seed.Store.ClaimNotificationAsync(key, cancellationToken).ConfigureAwait(true);
		bool pending = await seed.Store.ClaimNotificationAsync(key, cancellationToken).ConfigureAwait(true);
		await seed.Store.CompleteNotificationAsync(key, cancellationToken).ConfigureAwait(true);
		await seed.Store.CompleteNotificationAsync(key, cancellationToken).ConfigureAwait(true);
		bool sent = await seed.Store.ClaimNotificationAsync(key, cancellationToken).ConfigureAwait(true);

		Assert.True(first);
		Assert.True(pending);
		Assert.False(sent);
	}

	[Fact]
	public async Task ClaimNotificationAsync_ForAnotherOccurrence_ClaimsTheSamePersonAgain()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		AlertNotificationKey key = await NotificationKeyAsync(seed, cancellationToken).ConfigureAwait(true);
		NotificationOccurrence sent = key.Occurrence;
		NotificationOccurrence reminder = sent with { Purpose = AlertNotificationPurpose.Reminder, Deadline = Microseconds(DateTime.UtcNow) };
		NotificationOccurrence[] others =
		[
			sent with { RunNumber = 2 },
			sent with { PlanNumber = 2 },
			sent with { Repeat = 2 },
			sent with { Level = 2 },
			sent with { Purpose = AlertNotificationPurpose.Fallback },
			reminder,
			reminder with { Deadline = reminder.Deadline!.Value.AddHours(1) }
		];
		_ = await seed.Store.ClaimNotificationAsync(key, cancellationToken).ConfigureAwait(true);
		await seed.Store.CompleteNotificationAsync(key, cancellationToken).ConfigureAwait(true);

		foreach (NotificationOccurrence occurrence in others)
		{
			AlertNotificationKey other = key with { Occurrence = occurrence };
			Assert.True(await seed.Store.ClaimNotificationAsync(other, cancellationToken).ConfigureAwait(true), occurrence.ToString());
			await seed.Store.CompleteNotificationAsync(other, cancellationToken).ConfigureAwait(true);
			Assert.False(await seed.Store.ClaimNotificationAsync(other, cancellationToken).ConfigureAwait(true), occurrence.ToString());
		}
	}

	[Fact]
	public async Task CompleteNotificationAsync_WithoutAClaim_Throws()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		AlertNotificationKey key = await NotificationKeyAsync(seed, cancellationToken).ConfigureAwait(true);

		await Assert.ThrowsAsync<InvalidOperationException>(() => seed.Store.CompleteNotificationAsync(key, cancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	public async Task GetNotifiedChannelsAsync_AnswersEachSentChannelOnceOverAllRuns()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		AlertNotificationKey email = await NotificationKeyAsync(seed, cancellationToken).ConfigureAwait(true);
		AlertNotificationKey emailOfRunTwo = email with { Occurrence = email.Occurrence with { RunNumber = 2 } };
		AlertNotificationKey sms = email with { Channel = NotificationType.Sms };
		AlertNotificationKey pendingCall = email with { Channel = NotificationType.PhoneCall };
		foreach (AlertNotificationKey key in new[] { email, emailOfRunTwo, sms })
		{
			_ = await seed.Store.ClaimNotificationAsync(key, cancellationToken).ConfigureAwait(true);
			await seed.Store.CompleteNotificationAsync(key, cancellationToken).ConfigureAwait(true);
		}

		_ = await seed.Store.ClaimNotificationAsync(pendingCall, cancellationToken).ConfigureAwait(true);

		IReadOnlyList<NotificationType> channels = await seed.Store.GetNotifiedChannelsAsync(email.AlertId, email.UserId.GetValueOrDefault(), cancellationToken).ConfigureAwait(true);

		Assert.Equal([NotificationType.Email, NotificationType.Sms], channels.Order());
	}

	[Fact]
	public async Task ClaimNotificationAsync_ForAGroup_ClaimsOnePostForEachGroup()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		AlertNotificationKey person = await NotificationKeyAsync(seed, cancellationToken).ConfigureAwait(true);
		AlertNotificationKey group = person with { UserId = null, GroupId = Guid.NewGuid() };
		AlertNotificationKey otherGroup = group with { GroupId = Guid.NewGuid() };
		// The same identifier as a person is another recipient.
		AlertNotificationKey samePersonId = group with { GroupId = person.UserId };

		bool first = await seed.Store.ClaimNotificationAsync(group, cancellationToken).ConfigureAwait(true);
		bool pending = await seed.Store.ClaimNotificationAsync(group, cancellationToken).ConfigureAwait(true);
		await seed.Store.CompleteNotificationAsync(group, cancellationToken).ConfigureAwait(true);
		bool sent = await seed.Store.ClaimNotificationAsync(group, cancellationToken).ConfigureAwait(true);

		Assert.True(first);
		Assert.True(pending);
		Assert.False(sent);
		Assert.True(await seed.Store.ClaimNotificationAsync(otherGroup, cancellationToken).ConfigureAwait(true));
		Assert.True(await seed.Store.ClaimNotificationAsync(person, cancellationToken).ConfigureAwait(true));
		Assert.True(await seed.Store.ClaimNotificationAsync(samePersonId, cancellationToken).ConfigureAwait(true));
		await Assert.ThrowsAsync<InvalidOperationException>(() => seed.Store.CompleteNotificationAsync(group with { GroupId = Guid.NewGuid() }, cancellationToken)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, true)]
	public async Task NotificationKey_WithoutExactlyOneRecipient_IsAnArgumentException(bool person, bool group)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		AlertNotificationKey key = await NotificationKeyAsync(seed, cancellationToken).ConfigureAwait(true) with
		{
			UserId = person ? Guid.NewGuid() : null,
			GroupId = group ? Guid.NewGuid() : null
		};

		await Assert.ThrowsAsync<ArgumentException>(() => seed.Store.ClaimNotificationAsync(key, cancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentException>(() => seed.Store.CompleteNotificationAsync(key, cancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	public async Task GetNotifiedChannelsAsync_DoesNotCountAGroupPost()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		AlertNotificationKey person = await NotificationKeyAsync(seed, cancellationToken).ConfigureAwait(true);
		Guid userId = person.UserId.GetValueOrDefault();
		AlertNotificationKey group = person with { UserId = null, GroupId = userId, Channel = NotificationType.Slack };
		foreach (AlertNotificationKey key in new[] { person, group })
		{
			_ = await seed.Store.ClaimNotificationAsync(key, cancellationToken).ConfigureAwait(true);
			await seed.Store.CompleteNotificationAsync(key, cancellationToken).ConfigureAwait(true);
		}

		IReadOnlyList<NotificationType> channels = await seed.Store.GetNotifiedChannelsAsync(person.AlertId, userId, cancellationToken).ConfigureAwait(true);

		Assert.Equal([NotificationType.Email], channels);
	}

	[Fact]
	public async Task ClaimAutomationRulesAsync_GivesARuleToOneRunOfAnAlert()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Alert alert = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);
		Alert otherAlert = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);
		Guid first = await seed.AutomationRuleAsync(cancellationToken).ConfigureAwait(true);
		Guid second = await seed.AutomationRuleAsync(cancellationToken).ConfigureAwait(true);

		IReadOnlyList<Guid> claimed = await seed.Store.ClaimAutomationRulesAsync(alert.Id, 1, [first, first], cancellationToken).ConfigureAwait(true);
		IReadOnlyList<Guid> retried = await seed.Store.ClaimAutomationRulesAsync(alert.Id, 1, [first], cancellationToken).ConfigureAwait(true);
		Assert.Equal(2, await seed.Store.StartNewRunAsync(alert.Id, 1, cancellationToken).ConfigureAwait(true));
		IReadOnlyList<Guid> later = await seed.Store.ClaimAutomationRulesAsync(alert.Id, 2, [second, first], cancellationToken).ConfigureAwait(true);
		IReadOnlyList<Guid> elsewhere = await seed.Store.ClaimAutomationRulesAsync(otherAlert.Id, 1, [second, first], cancellationToken).ConfigureAwait(true);

		Assert.Equal([first], claimed);
		Assert.Equal([first], retried);
		Assert.Equal([second], later);
		Assert.Equal([second, first], elsewhere);
	}

	[Fact]
	public async Task AppendEventAsync_AddsAnEntryForEachCall()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Alert alert = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);
		AlertEvent entry = new() { AlertId = alert.Id, RunNumber = 1, Kind = AlertEventKind.Notified, Detail = "level 1" };

		await seed.Store.AppendEventAsync(entry, cancellationToken).ConfigureAwait(true);
		await seed.Store.AppendEventAsync(entry, cancellationToken).ConfigureAwait(true);

		// The interface has no member that reads history.
		NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT count(*) FROM opsrotaplus.alert_events WHERE alert_id = $1 AND detail = 'level 1'");
		await using (command.ConfigureAwait(true))
		{
			command.Parameters.Add(new NpgsqlParameter { Value = alert.Id });
			Assert.Equal(2L, await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(true));
		}
	}

	[Theory]
	[InlineData(null)]
	[InlineData("rota")]
	public void AddOpsRotaPlusPostgreSQL_RegistersTheAlertStoreUnderTheServiceKey(string? serviceKey)
	{
		ServiceCollection services = [];
		services.AddSingleton(fixture.DataSource);
		services.AddOpsRotaPlusPostgreSQL(serviceKey);

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.IsType<OpsRotaPlusAlertStore>(provider.GetRequiredKeyedService<IOpsRotaPlusAlertStore>(serviceKey));
	}

	// 512 is the limit of chk_alerts_dedup_key in 00002-alerts.pgsql.
	[Fact]
	public async Task CreateOrGetAsync_WithADedupKeyOfTheLongestLength_OpensAndOneMoreThrows()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		string longest = Guid.NewGuid().ToString("N").PadRight(512, 'x');

		AlertOpenResult opened = await seed.Store.CreateOrGetAsync(
			new AlertOpenRequest { AssignmentGroupId = groupId, DedupKey = longest }, AlertSeverity.High, cancellationToken).ConfigureAwait(true);

		Assert.True(opened.Created);
		await Assert.ThrowsAnyAsync<ArgumentException>(() => seed.Store.CreateOrGetAsync(
			new AlertOpenRequest { AssignmentGroupId = groupId, DedupKey = longest + "x" }, AlertSeverity.High, cancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	public async Task AcknowledgeAsync_Concurrently_ShowsTheOpenStatusToOneCaller()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Alert alert = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);

		AlertStatus?[] previous = await Task.WhenAll(Enumerable.Range(0, CONCURRENT_CALLS)
			.Select(_ => Task.Run(() => seed.Store.AcknowledgeAsync(alert.Id, _firstActor, cancellationToken), cancellationToken))).ConfigureAwait(true);

		Assert.Single(previous, static status => status == AlertStatus.Open);
		Assert.Equal(CONCURRENT_CALLS - 1, previous.Count(static status => status == AlertStatus.Acknowledged));
	}

	[Fact]
	public async Task ClaimAutomationRulesAsync_ForASupersededRun_ClaimsNothing()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Alert alert = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);
		Guid early = Guid.NewGuid();
		Guid late = Guid.NewGuid();
		_ = await seed.Store.ClaimAutomationRulesAsync(alert.Id, 1, [early], cancellationToken).ConfigureAwait(true);
		Assert.Equal(2, await seed.Store.StartNewRunAsync(alert.Id, 1, cancellationToken).ConfigureAwait(true));

		IReadOnlyList<Guid> superseded = await seed.Store.ClaimAutomationRulesAsync(alert.Id, 1, [early, late], cancellationToken).ConfigureAwait(true);
		IReadOnlyList<Guid> current = await seed.Store.ClaimAutomationRulesAsync(alert.Id, 2, [early, late], cancellationToken).ConfigureAwait(true);
		IReadOnlyList<Guid> unknown = await seed.Store.ClaimAutomationRulesAsync(Guid.NewGuid(), 1, [late], cancellationToken).ConfigureAwait(true);

		// What the run claimed while it was current stays its own, so a retry still starts it.
		Assert.Equal([early], superseded);
		Assert.Equal([late], current);
		Assert.Empty(unknown);
	}

	[Fact]
	public async Task ClaimAutomationRulesAsync_WhileTheRunNumberChanges_WaitsAndClaimsNothing()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Alert alert = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);
		Guid rule = Guid.NewGuid();
		NpgsqlConnection connection = await fixture.DataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(true);
		await using (connection.ConfigureAwait(true))
		{
			NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(true);
			await using (transaction.ConfigureAwait(true))
			{
				NpgsqlCommand supersede = new("UPDATE opsrotaplus.alerts SET run_number = 2 WHERE id = $1", connection, transaction);
				await using (supersede.ConfigureAwait(true))
				{
					supersede.Parameters.Add(new NpgsqlParameter { Value = alert.Id });
					_ = await supersede.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(true);
				}

				Task<IReadOnlyList<Guid>> claim = seed.Store.ClaimAutomationRulesAsync(alert.Id, 1, [rule], cancellationToken);
				await WaitUntilBlockedOrDoneAsync(claim, connection.ProcessID, cancellationToken).ConfigureAwait(true);
				await transaction.CommitAsync(cancellationToken).ConfigureAwait(true);

				Assert.Empty(await claim.ConfigureAwait(true));
			}
		}

		Assert.Equal([rule], await seed.Store.ClaimAutomationRulesAsync(alert.Id, 2, [rule], cancellationToken).ConfigureAwait(true));
	}

	// Returns once the task waits for a lock of the given backend, or has finished without waiting.
	private async Task WaitUntilBlockedOrDoneAsync(Task task, int blockingProcessId, CancellationToken cancellationToken)
	{
		while (!task.IsCompleted)
		{
			NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE $1 = ANY(pg_blocking_pids(pid)))");
			await using (command.ConfigureAwait(false))
			{
				command.Parameters.Add(new NpgsqlParameter { Value = blockingProcessId });
				if (await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true)
				{
					return;
				}
			}

			await Task.Delay(TimeSpan.FromMilliseconds(20), cancellationToken).ConfigureAwait(false);
		}
	}

	private static async Task<AlertNotificationKey> NotificationKeyAsync(AlertSeed seed, CancellationToken cancellationToken)
	{
		Alert alert = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);
		Guid userId = await seed.UserAsync(cancellationToken).ConfigureAwait(true);

		return new AlertNotificationKey
		{
			AlertId = alert.Id,
			Occurrence = new NotificationOccurrence { RunNumber = 1, PlanNumber = 1, Repeat = 1, Level = 1, Purpose = AlertNotificationPurpose.Page },
			UserId = userId,
			Channel = NotificationType.Email
		};
	}

	// PostgreSQL keeps microseconds; a finer value would not compare equal after a round trip.
	private static DateTime Microseconds(DateTime value)
		=> value.AddTicks(-(value.Ticks % TimeSpan.TicksPerMicrosecond));
}

/// <summary>Builds the alert store and the rows the alert tests need, through the public data operations.</summary>
internal sealed class AlertSeed
{
	private readonly NpgsqlDataSource _dataSource;

	public AlertSeed(OpsRotaPlusPostgreSqlContainerFixture fixture)
	{
		_dataSource = fixture.DataSource;
		Store = new OpsRotaPlusAlertStore(_dataSource);

		ServiceCollection services = [];
		services.AddSingleton(_dataSource);
		services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
		services.AddOpsRotaPlusPostgreSQL();
		DataOperations = services.BuildServiceProvider().GetRequiredService<IOpsRotaPlusDataOperations>();
	}

	public IOpsRotaPlusAlertStore Store { get; }

	public IOpsRotaPlusDataOperations DataOperations { get; }

	public Task<Guid> AssignmentGroupAsync(CancellationToken cancellationToken)
		=> DataOperations.CreateAssignmentGroupAsync(
			new AssignmentGroupCreateRequest { GroupId = $"alert-{Guid.NewGuid():N}", GroupName = $"Alerts {Guid.NewGuid():N}" },
			cancellationToken);

	public Task<Guid> UserAsync(CancellationToken cancellationToken)
	{
		string unique = Guid.NewGuid().ToString("N");

		return DataOperations.CreateUserAsync(new UserCreateRequest { UserId = $"u-{unique}", Email = $"{unique}@example.com" }, cancellationToken);
	}

	/// <summary>Opens a new alert in a new assignment group.</summary>
	public async Task<Alert> AlertAsync(CancellationToken cancellationToken)
	{
		Guid groupId = await AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		AlertOpenResult result = await Store.CreateOrGetAsync(
			new AlertOpenRequest { AssignmentGroupId = groupId, DedupKey = $"alert-{Guid.NewGuid():N}" },
			AlertSeverity.High,
			cancellationToken).ConfigureAwait(true);

		return result.Alert;
	}

	// Inactive, so the rule does not show up in the automation rule tests that share the database.
	public Task<Guid> AutomationRuleAsync(CancellationToken cancellationToken)
		=> DataOperations.CreateAutomationRuleAsync(
			new AutomationRuleCreateRequest
			{
				Tool = AutomationTool.Workflow,
				ToolConfig = new JsonObject { ["workflow_name"] = "Restart", ["workflow_version"] = "V1" },
				IsActive = false
			},
			cancellationToken);
}
