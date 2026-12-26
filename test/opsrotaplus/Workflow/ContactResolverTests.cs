// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Workflow.Internal;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Tests the addresses the contact resolver finds and the messages the message composer writes.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContactResolverTests
{
	private const string Metadata = """
		{"pushRecipientId": "push-1", "slackChannelId": "C123", "teamsChannelKey": "ops", "webhookConnection": "pager.hook_1"}
		""";

	private static readonly Guid Id = Guid.Parse("00000000-0000-0000-0000-000000000001");

	// The expected sources are the ones IOpsRotaPlusContactResolver documents.
	[Theory]
	[InlineData(NotificationType.Email, "jane@example.com")]
	[InlineData(NotificationType.Sms, "+15550100200")]
	[InlineData(NotificationType.PhoneCall, "+15550100200")]
	[InlineData(NotificationType.PushNotification, "push-1")]
	[InlineData(NotificationType.Slack, "C123")]
	[InlineData(NotificationType.MicrosoftTeams, "ops")]
	[InlineData(NotificationType.Webhook, "pager.hook_1")]
	public async Task ResolveUserAddress_ReadsTheSourceOfTheChannel(NotificationType channel, string expected)
	{
		OpsRotaPlusContactResolver resolver = ResolverForUser(User(Metadata));

		Assert.Equal(expected, await resolver.ResolveUserAddressAsync(Id, channel, TestContext.Current.CancellationToken));
	}

	[Theory]
	[InlineData(NotificationType.Email, null)]
	[InlineData(NotificationType.Sms, null)]
	[InlineData(NotificationType.PhoneCall, null)]
	[InlineData(NotificationType.PushNotification, null)]
	[InlineData(NotificationType.Slack, "C123")]
	[InlineData(NotificationType.MicrosoftTeams, "ops")]
	[InlineData(NotificationType.Webhook, "pager.hook_1")]
	public async Task ResolveGroupAddress_AnswersForSlackTeamsAndWebhookOnly(NotificationType channel, string? expected)
	{
		OpsRotaPlusContactResolver resolver = ResolverForGroup(Group(Metadata));

		Assert.Equal(expected, await resolver.ResolveGroupAddressAsync(Id, channel, TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task Resolve_InactiveOrUnknown_AnswersNone()
	{
		CancellationToken token = TestContext.Current.CancellationToken;

		Assert.Null(await ResolverForUser(User(Metadata) with { IsActive = false }).ResolveUserAddressAsync(Id, NotificationType.Email, token));
		Assert.Null(await ResolverForUser(null).ResolveUserAddressAsync(Id, NotificationType.Email, token));
		Assert.Null(await ResolverForGroup(Group(Metadata) with { IsActive = false }).ResolveGroupAddressAsync(Id, NotificationType.Slack, token));
		Assert.Null(await ResolverForGroup(null).ResolveGroupAddressAsync(Id, NotificationType.Slack, token));
	}

	// A metadata value that is missing, blank or not a string is no address.
	[Theory]
	[InlineData("""{}""")]
	[InlineData("""{"slackChannelId": 42}""")]
	[InlineData("""{"slackChannelId": {"id": "C1"}}""")]
	[InlineData("""{"slackChannelId": null}""")]
	[InlineData("""{"slackChannelId": "  "}""")]
	[InlineData("""["slackChannelId"]""")]
	public async Task ResolveUserAddress_UnusableMetadata_AnswersNone(string metadata)
	{
		OpsRotaPlusContactResolver resolver = ResolverForUser(User(metadata));

		Assert.Null(await resolver.ResolveUserAddressAsync(Id, NotificationType.Slack, TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task ResolveUserAddress_BlankOrMissingColumn_AnswersNone()
	{
		OpsRotaPlusContactResolver resolver = ResolverForUser(User(Metadata) with { Email = " ", Phone = null });

		Assert.Null(await resolver.ResolveUserAddressAsync(Id, NotificationType.Email, TestContext.Current.CancellationToken));
		Assert.Null(await resolver.ResolveUserAddressAsync(Id, NotificationType.Sms, TestContext.Current.CancellationToken));
	}

	// The rule for a connection name is the one of ConnectionDefinition.Name: 1 to 64 ASCII letters, digits, '.', '_' or '-'.
	[Theory]
	[InlineData("https://hooks.example.com/T0/secret")]
	[InlineData("two words")]
	[InlineData("caf\u00e9")]
	[InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
	public async Task ResolveUserAddress_NotAConnectionName_AnswersNone(string value)
	{
		OpsRotaPlusContactResolver resolver = ResolverForUser(User(new JsonObject { ["webhookConnection"] = value }.ToJsonString()));

		Assert.Null(await resolver.ResolveUserAddressAsync(Id, NotificationType.Webhook, TestContext.Current.CancellationToken));
	}

	[Theory]
	[InlineData(AlertNotificationPurpose.Page, "needs acknowledgement")]
	[InlineData(AlertNotificationPurpose.Reminder, "deadline reminder")]
	[InlineData(AlertNotificationPurpose.Fallback, "nobody acknowledged")]
	[InlineData(AlertNotificationPurpose.Notice, "deadline cannot be read")]
	public async Task Compose_SaysWhyThePersonIsNotified(AlertNotificationPurpose purpose, string expected)
	{
		AlertMessage message = await ComposeAsync(Alert(), NotificationType.Email, purpose);

		Assert.Contains(expected, message.Subject, StringComparison.OrdinalIgnoreCase);
		Assert.StartsWith(message.Subject, message.Body, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Compose_Email_NamesTheAlert()
	{
		AlertMessage message = await ComposeAsync(Alert(), NotificationType.Email);

		Assert.Contains("High", message.Subject, StringComparison.Ordinal);
		Assert.Contains("disk-full", message.Subject, StringComparison.Ordinal);
		Assert.Contains(Id.ToString(), message.Body, StringComparison.Ordinal);
		Assert.Contains("Level: 2", message.Body, StringComparison.Ordinal);
		Assert.Contains("INC-7", message.Body, StringComparison.Ordinal);
		Assert.Contains("2026-03-04 05:06 UTC", message.Body, StringComparison.Ordinal);
		Assert.Contains("2026-03-04 09:00 UTC", message.Body, StringComparison.Ordinal);
		Assert.Contains("""{"host":"db1"}""", message.Body, StringComparison.Ordinal);
	}

	// A text message is billed by its length and a call reads the body aloud, so neither quotes the data.
	[Theory]
	[InlineData(NotificationType.Sms)]
	[InlineData(NotificationType.PhoneCall)]
	[InlineData(NotificationType.PushNotification)]
	public async Task Compose_ShortChannel_QuotesNoData(NotificationType channel)
	{
		AlertMessage message = await ComposeAsync(Alert(), channel);

		Assert.DoesNotContain("db1", message.Body, StringComparison.Ordinal);
		Assert.Contains("disk-full", message.Body, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Compose_HugeKeyAndData_StaysWithinTheLimits()
	{
		Alert alert = Alert() with
		{
			DedupKey = new string('k', 5000),
			Data = new JsonObject { ["log"] = new string('x', 100_000) },
		};

		AlertMessage message = await ComposeAsync(alert, NotificationType.Email);

		Assert.Equal(AlertMessage.MaxSubjectLength, message.Subject.Length);
		Assert.True(message.Body.Length <= AlertMessage.MaxBodyLength);
		Assert.Contains("...", message.Body, StringComparison.Ordinal);
		Assert.True(message.Body.Count(c => c == 'x') < 1000);
	}

	// A line break in a subject would let the caller of an alert add e-mail headers.
	[Fact]
	public async Task Compose_KeyWithLineBreaks_KeepsTheSubjectOnOneLine()
	{
		AlertMessage message = await ComposeAsync(Alert() with { DedupKey = "a\r\nBcc: x\tb" }, NotificationType.Email);

		Assert.DoesNotContain(message.Subject, char.IsControl);
	}

	// The cut falls inside a surrogate pair for one of the two offsets.
	[Theory]
	[InlineData("")]
	[InlineData("a")]
	public async Task Compose_CutKey_KeepsSurrogatePairsWhole(string prefix)
	{
		Alert alert = Alert() with { DedupKey = prefix + string.Concat(Enumerable.Repeat("\U0001F525", 200)) };

		AlertMessage message = await ComposeAsync(alert, NotificationType.Email);

		Assert.False(char.IsHighSurrogate(message.Subject[^1]));
		Assert.True(message.Subject.Length <= AlertMessage.MaxSubjectLength);
	}

	private static Task<AlertMessage> ComposeAsync(Alert alert, NotificationType channel, AlertNotificationPurpose purpose = AlertNotificationPurpose.Page)
		=> new OpsRotaPlusMessageComposer().ComposeAsync(alert, 2, Id, channel, purpose, TestContext.Current.CancellationToken);

	private static Alert Alert() => new()
	{
		Id = Id,
		AssignmentGroupId = Id,
		DedupKey = "disk-full",
		Status = AlertStatus.Open,
		RunNumber = 1,
		Severity = AlertSeverity.High,
		Data = new JsonObject { ["host"] = "db1" },
		TicketReference = "INC-7",
		OpenedAt = new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc),
		Deadline = new AlertDeadline { ResolveBy = new DateTime(2026, 3, 4, 9, 0, 0, DateTimeKind.Utc) },
	};

	private static OpsRotaPlusContactResolver ResolverForUser(User? user)
		=> new(SingleMethodProxy.Create<IOpsRotaPlusDataOperations>(
			nameof(IOpsRotaPlusDataOperations.GetUserByIdAsync),
			_ => Task.FromResult(user)));

	private static OpsRotaPlusContactResolver ResolverForGroup(Group? group)
		=> new(SingleMethodProxy.Create<IOpsRotaPlusDataOperations>(
			nameof(IOpsRotaPlusDataOperations.GetGroupByIdAsync),
			_ => Task.FromResult(group)));

	private static User User(string metadata) => new()
	{
		Id = Id,
		UserId = "jane",
		Email = "jane@example.com",
		Phone = "+15550100200",
		Metadata = JsonNode.Parse(metadata)!,
		IsActive = true,
		CreatedAt = DateTime.UnixEpoch,
		UpdatedAt = DateTime.UnixEpoch,
	};

	private static Group Group(string metadata) => new()
	{
		Id = Id,
		Name = "operations",
		Metadata = JsonNode.Parse(metadata)!,
		IsActive = true,
		CreatedAt = DateTime.UnixEpoch,
		UpdatedAt = DateTime.UnixEpoch,
	};
}
