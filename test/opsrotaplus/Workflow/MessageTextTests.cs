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
	private static async Task<AlertMessage> ComposeAsync(NotificationType channel, string dedupKey = "disk-full", string? ticket = null, string data = "x")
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
			Data = new JsonObject { ["summary"] = data },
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

	[Fact]
	public async Task AnOrdinaryPage_KeepsItsTextAsItIs()
	{
		AlertMessage message = await ComposeAsync(NotificationType.Email, "a<b>&[c](d)", "INC<1>").ConfigureAwait(true);

		Assert.Contains("a<b>&[c](d)", message.Subject, StringComparison.Ordinal);
		Assert.Contains("Ticket: INC<1>", message.Body, StringComparison.Ordinal);
	}
}
