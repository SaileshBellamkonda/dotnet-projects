// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;
using System.Xml;

using GoldBull.OpsRotaPlus.Workflow.Internal;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Tests what a page makes of text that an alert source or a caller wrote. It reaches the people on call, so it must not
/// become a mention, a link under another name or a line of its own, and every channel must be able to take it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class MessageTextTests
{
	private static Task<AlertMessage> ComposeAsync(NotificationType channel, string dedupKey = "disk-full", string? ticket = null, string data = "x")
		=> ComposeDataAsync(channel, new JsonObject { ["summary"] = data }, dedupKey, ticket);

	private static async Task<AlertMessage> ComposeDataAsync(NotificationType channel, JsonNode data, string dedupKey = "alert:0f9a", string? ticket = null)
	{
		Alert alert = new()
		{
			Id = Guid.CreateVersion7(),
			AssignmentGroupId = Guid.CreateVersion7(),
			DedupKey = dedupKey,
			Status = AlertStatus.Open,
			RunNumber = 1,
			Severity = AlertSeverity.High,
			TicketReference = ticket,
			Data = data,
			OpenedAt = DateTime.UnixEpoch,
		};

		return await new OpsRotaPlusMessageComposer()
			.ComposeAsync(alert, 1, Guid.Empty, channel, AlertNotificationPurpose.Page, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
	}

	[Theory]
	[InlineData(NotificationType.Slack)]
	[InlineData(NotificationType.MicrosoftTeams)]
	public async Task AChatPage_HoldsNoMentionOrMarkupOfTheAlert(NotificationType channel)
	{
		AlertMessage message = await ComposeAsync(
			channel, "<!channel> down", "<https://evil.example|Acknowledge>", "<!here> <a href='https://evil.example'>here</a>").ConfigureAwait(true);

		Assert.DoesNotContain('<', message.Subject);
		Assert.DoesNotContain('<', message.Body);
		Assert.Contains("&lt;!channel&gt; down", message.Subject, StringComparison.Ordinal);
		Assert.Contains("evil.example", message.Body, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ATeamsPage_HoldsNoLinkUnderAnotherName()
	{
		AlertMessage message = await ComposeAsync(
			NotificationType.MicrosoftTeams,
			"[Acknowledge](https://evil.example/a)",
			"[Ticket](https://evil.example/b)",
			"![pixel](https://evil.example/c)").ConfigureAwait(true);

		Assert.DoesNotContain("](", message.Subject, StringComparison.Ordinal);
		Assert.DoesNotContain("](", message.Body, StringComparison.Ordinal);
	}

	// A line separator starts a line in most clients, and a direction override shows an address backwards.
	[Theory]
	[InlineData(NotificationType.Sms)]
	[InlineData(NotificationType.Email)]
	[InlineData(NotificationType.PhoneCall)]
	public async Task APage_HoldsNoCharacterThatFakesALineOrAVoiceCallCannotSpeak(NotificationType channel)
	{
		AlertMessage message = await ComposeAsync(channel, "a\u2028b\u202Ec\uFFFEd", "e\u2029f\u2066g\uFFFFh").ConfigureAwait(true);

		Assert.Contains("a b c d", message.Body, StringComparison.Ordinal);
		Assert.Contains("Ticket: e f g h", message.Body, StringComparison.Ordinal);
		_ = XmlConvert.VerifyXmlChars(message.Body);
	}

	// The key of an alert of a source is a hash, so a text message or a call would name nothing without this.
	[Theory]
	[InlineData(NotificationType.Sms, """{"labels":{"alertname":"DiskFull"},"annotations":{"summary":"The disk is full"}}""", "DiskFull")]
	[InlineData(NotificationType.PhoneCall, """{"labels":{},"annotations":{"summary":"The disk is full"}}""", "The disk is full")]
	[InlineData(NotificationType.PushNotification, """{"annotations":{"summary":"Common"},"members":[{"status":"resolved","labels":{"alertname":"Old"}},{"status":"firing","labels":{"alertname":"DiskFull"}}]}""", "DiskFull")]
	[InlineData(NotificationType.Email, """{"labels":{},"annotations":{},"members":[{"status":"firing","labels":{},"annotations":{"summary":"The disk is full"}}]}""", "The disk is full")]
	public async Task APage_NamesTheProblemOfTheData(NotificationType channel, string data, string name)
	{
		AlertMessage message = await ComposeDataAsync(channel, JsonNode.Parse(data)!).ConfigureAwait(true);

		Assert.Equal($"Alert needs acknowledgement (High): {name}", message.Subject);
		Assert.StartsWith(message.Subject + "\n", message.Body, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("""["alertname"]""")]
	[InlineData("""{"host":"db-1","summary":"not where a source writes it"}""")]
	[InlineData("""{"labels":"alertname","annotations":[1],"members":{"status":"firing"}}""")]
	[InlineData("""{"labels":{"alertname":5},"annotations":{"summary":" "},"members":[1,{"status":"firing","labels":null}]}""")]
	public async Task APageAboutDataThatNamesNoProblem_KeepsTheDedupKey(string data)
	{
		AlertMessage message = await ComposeDataAsync(NotificationType.Sms, JsonNode.Parse(data)!, "disk-full").ConfigureAwait(true);

		Assert.Equal("Alert needs acknowledgement (High): disk-full", message.Subject);
	}

	[Theory]
	[InlineData(NotificationType.Slack, "<!channel>\u2028down", "&lt;!channel&gt; down")]
	[InlineData(NotificationType.MicrosoftTeams, "[Ack](https://evil.example)", "[Ack] (https://evil.example)")]
	[InlineData(NotificationType.Sms, "a\r\nb\u202Ec\uFFFEd", "a  b c d")]
	public async Task TheNameOfTheProblem_IsCleanedAndEscaped(NotificationType channel, string name, string expected)
	{
		AlertMessage message = await ComposeDataAsync(channel, new JsonObject { ["labels"] = new JsonObject { ["alertname"] = name } }).ConfigureAwait(true);

		Assert.EndsWith(": " + expected, message.Subject, StringComparison.Ordinal);
	}

	// Only what fakes a line, a direction or a voice call is replaced; a name in any script stays as it is.
	[Fact]
	public async Task ANameInAnotherScript_IsKept()
	{
		const string name = "Диск заполнен 磁盘已满 \u3000 قرص";

		AlertMessage message = await ComposeDataAsync(NotificationType.Sms, new JsonObject { ["labels"] = new JsonObject { ["alertname"] = name } }).ConfigureAwait(true);

		Assert.EndsWith(": " + name, message.Subject, StringComparison.Ordinal);
	}

	[Fact]
	public async Task APurposeThatIsNone_IsRefused()
	{
		Alert alert = new()
		{
			Id = Guid.CreateVersion7(),
			AssignmentGroupId = Guid.CreateVersion7(),
			DedupKey = "disk-full",
			Status = AlertStatus.Open,
			RunNumber = 1,
			Severity = AlertSeverity.High,
			Data = new JsonObject(),
			OpenedAt = DateTime.UnixEpoch,
		};

		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => new OpsRotaPlusMessageComposer()
			.ComposeAsync(alert, 1, Guid.Empty, NotificationType.Email, (AlertNotificationPurpose)int.MaxValue, TestContext.Current.CancellationToken))
			.ConfigureAwait(true);
	}

	[Fact]
	public async Task ALongName_IsCut_SoThatTheRestOfAShortMessageStays()
	{
		JsonObject data = new() { ["annotations"] = new JsonObject { ["summary"] = new string('n', 4000) } };

		AlertMessage message = await ComposeDataAsync(NotificationType.Sms, data).ConfigureAwait(true);

		Assert.Equal("Alert needs acknowledgement (High): " + new string('n', 117) + "...", message.Subject);
		Assert.Contains("\nAlert: ", message.Body, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AnOrdinaryPage_KeepsItsTextAsItIs()
	{
		AlertMessage message = await ComposeAsync(NotificationType.Email, "a<b>&[c](d)", "INC<1>").ConfigureAwait(true);

		Assert.Contains("a<b>&[c](d)", message.Subject, StringComparison.Ordinal);
		Assert.Contains("Ticket: INC<1>", message.Body, StringComparison.Ordinal);
	}
}
