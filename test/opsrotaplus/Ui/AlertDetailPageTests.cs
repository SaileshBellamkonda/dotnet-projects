// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Ui.Pages;

namespace GoldBull.OpsRotaPlus.Ui;

/// <summary>One alert: what it shows of untrusted data, and which actions it offers to whom.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AlertDetailPageTests : OpsRotaPlusUiTestContext
{
	private const string GET = nameof(IOpsRotaPlusApiClient.GetAlertAsync);

	private static readonly Guid _id = Guid.Parse("00000000-0000-0000-0000-000000000001");

	private static readonly string[] _actions = ["action-acknowledge", "action-resolve", "action-reassign", "action-refresh-deadline", "action-link-ticket"];

	[Fact]
	public void Detail_ShowsSeverityDeadlineItsSourceAndTheTimeline()
	{
		AlertResponse alert = Alert(_id, resolveBy: Now.AddHours(4), origin: "Ticket");
		Returns(alert with { Deadline = alert.Deadline with { OnHoldSince = Now.AddHours(1) } },
			History("Acknowledged", actor: BobId, detail: "from the phone"));

		IRenderedComponent<AlertDetailPage> page = Open();

		page.WaitForAssertion(() => Assert.Contains("High", page.Find("[data-testid=alert-severity]").TextContent, StringComparison.Ordinal));
		Assert.Contains("2026-03-01 12:00", page.Find("[data-testid=alert-deadline]").TextContent, StringComparison.Ordinal);
		Assert.Contains("ticket", page.Find("[data-testid=alert-deadline-origin]").TextContent, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("2026-03-01 09:00", page.Find("[data-testid=alert-on-hold]").TextContent, StringComparison.Ordinal);
		string entry = page.Find("[data-testid=alert-history-entry]").TextContent;
		Assert.Contains("Acknowledged", entry, StringComparison.Ordinal);
		Assert.Contains("Bob Roe", entry, StringComparison.Ordinal);
		Assert.Contains("from the phone", entry, StringComparison.Ordinal);

		// A deadline comes from the ticket or an SLA target; no control sets one.
		Assert.Empty(page.FindAll("input[type=datetime-local], input[type=date], input[type=time]"));
	}

	[Fact]
	public void Detail_UntrustedDataIsText_AndOnlyWebAddressesBecomeLinks()
	{
		JsonObject data = new()
		{
			["labels"] = new JsonObject { ["alertname"] = "<script>alert(1)</script>" },
			["annotations"] = new JsonObject
			{
				["runbook"] = "https://wiki.example.com/disk",
				["dashboard"] = "http://graphs.example.com",
				["evil"] = "javascript:alert(1)",
				["data"] = "data:text/html,<b>x</b>",
				["file"] = "file:///etc/passwd",
				["relative"] = "//other.example.com/x"
			},
			["members"] = new JsonArray(new JsonObject { ["generatorURL"] = "vbscript:msgbox" })
		};
		Returns(Alert(_id, data: data) with { TicketReference = "javascript:alert(2)" });

		IRenderedComponent<AlertDetailPage> page = Open();

		page.WaitForAssertion(() => Assert.Contains("<script>", page.Markup.Replace("&lt;", "<", StringComparison.Ordinal).Replace("&gt;", ">", StringComparison.Ordinal), StringComparison.Ordinal));
		Assert.Empty(page.FindAll("script, b"));
		string?[] links = [.. page.FindAll("[data-testid=alert-annotation] a, [data-testid=alert-label] a, [data-testid=alert-members] a").Select(static link => link.GetAttribute("href"))];
		Assert.Equal(["http://graphs.example.com", "https://wiki.example.com/disk"], links.Order(StringComparer.Ordinal));
		Assert.All(page.FindAll("[data-testid=alert-annotation] a"), static link => Assert.Equal("noopener noreferrer", link.GetAttribute("rel")));
		Assert.DoesNotContain(page.FindAll("a"), static link => link.GetAttribute("href")!.StartsWith("javascript", StringComparison.OrdinalIgnoreCase));
	}

	[Theory]
	[InlineData("Open", "action-acknowledge action-resolve action-reassign action-refresh-deadline action-link-ticket")]
	[InlineData("Acknowledged", "action-resolve action-reassign action-refresh-deadline action-link-ticket")]
	[InlineData("Resolved", "")]
	public void Detail_OffersWhatFitsTheStatus(string status, string offered)
	{
		ArgumentNullException.ThrowIfNull(offered);
		Grant(OpsRotaPlusApiPolicyNames.READ, OpsRotaPlusApiPolicyNames.RESPOND, OpsRotaPlusApiPolicyNames.MANAGE);
		Returns(Alert(_id, status));

		IRenderedComponent<AlertDetailPage> page = Open();

		page.WaitForAssertion(() => Assert.Contains(status, page.Find("[data-testid=alert-status]").TextContent, StringComparison.Ordinal));
		page.WaitForAssertion(() => Assert.Equal(
			offered.Split(' ', StringSplitOptions.RemoveEmptyEntries),
			_actions.Where(action => page.FindAll($"[data-testid={action}]").Count > 0)));
	}

	[Theory]
	[InlineData(new[] { OpsRotaPlusApiPolicyNames.READ }, "")]
	[InlineData(new[] { OpsRotaPlusApiPolicyNames.READ, OpsRotaPlusApiPolicyNames.RESPOND }, "action-acknowledge action-resolve action-reassign action-refresh-deadline")]
	[InlineData(new[] { OpsRotaPlusApiPolicyNames.READ, OpsRotaPlusApiPolicyNames.MANAGE }, "action-link-ticket")]
	public void Detail_OffersOnlyWhatTheUserMayDo(string[] policies, string offered)
	{
		ArgumentNullException.ThrowIfNull(offered);
		Grant(policies);
		Returns(Alert(_id));

		IRenderedComponent<AlertDetailPage> page = Open();

		page.WaitForAssertion(() => Assert.NotNull(page.Find("[data-testid=alert-status]")));
		page.WaitForAssertion(() => Assert.Equal(
			offered.Split(' ', StringSplitOptions.RemoveEmptyEntries),
			_actions.Where(action => page.FindAll($"[data-testid={action}]").Count > 0)));
	}

	[Fact]
	public void Acknowledge_WhileItRuns_IsNotSentTwice_AndThenReloads()
	{
		TaskCompletionSource<object> answer = new();
		IRenderedComponent<AlertDetailPage> page = OpenAsResponder();
		Api.Waits(nameof(IOpsRotaPlusApiClient.AcknowledgeAlertAsync), _ => answer.Task);

		page.Find("[data-testid=action-acknowledge]").Click();
		page.Find("[data-testid=action-acknowledge]").Click();

		page.WaitForAssertion(() => Assert.True(page.Find("[data-testid=action-acknowledge]").HasAttribute("disabled")));
		Returns(Alert(_id, "Acknowledged"));
		answer.SetResult(FakeApi.Answer(new AlertStatusChangeResponse { PreviousStatus = "Open" }));
		page.WaitForAssertion(() => Assert.Contains("Acknowledged", page.Find("[data-testid=alert-status]").TextContent, StringComparison.Ordinal));
		Assert.Single(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.AcknowledgeAlertAsync));
		Assert.Equal(_id, Api.Calls.Single(static call => call.Name == nameof(IOpsRotaPlusApiClient.AcknowledgeAlertAsync)).Arguments[0]);
	}

	[Fact]
	public void Actions_SendWhatWasChosen()
	{
		Guid other = Guid.Parse("22222222-2222-3333-4444-555555555555");
		Api.Returns(nameof(IOpsRotaPlusApiClient.ListAssignmentGroupsAsync), FakeApi.Items(Group(GroupId, "network"), Group(other, "storage")));
		Grant(OpsRotaPlusApiPolicyNames.READ, OpsRotaPlusApiPolicyNames.RESPOND, OpsRotaPlusApiPolicyNames.MANAGE);
		Returns(Alert(_id));
		IRenderedComponent<AlertDetailPage> page = Open();
		page.WaitForAssertion(() => page.Find("[data-testid=action-reassign]"));

		page.Find("[data-testid=reassign-group]").Change(other.ToString());
		page.Find("[data-testid=action-reassign]").Click();
		page.WaitForAssertion(() => Assert.Contains(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.ReassignAlertAsync)));
		page.Find("[data-testid=action-refresh-deadline]").Click();
		page.WaitForAssertion(() => Assert.Contains(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.RefreshAlertDeadlineAsync)));
		page.Find("[data-testid=ticket-input]").Change(" OPS-42 ");
		page.Find("[data-testid=action-link-ticket]").Click();
		page.WaitForAssertion(() => Assert.Contains(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.LinkAlertTicketAsync)));
		page.Find("[data-testid=action-resolve]").Click();
		page.WaitForAssertion(() => Assert.Contains(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.ResolveAlertAsync)));

		Assert.Equal(other, ((ReassignAlertRequest)Sent(nameof(IOpsRotaPlusApiClient.ReassignAlertAsync))[1]!).AssignmentGroupId);
		Assert.Equal("OPS-42", ((LinkTicketRequest)Sent(nameof(IOpsRotaPlusApiClient.LinkAlertTicketAsync))[1]!).TicketReference);
	}

	[Fact]
	public void AnAction_OnAnAlertThatWasClosed_SaysSoAndReloads()
	{
		IRenderedComponent<AlertDetailPage> page = OpenAsResponder();
		Api.Returns(nameof(IOpsRotaPlusApiClient.AcknowledgeAlertAsync), FakeApi.Answer<AlertStatusChangeResponse>(null, HttpStatusCode.Conflict));
		Returns(Alert(_id, "Resolved"));

		page.Find("[data-testid=action-acknowledge]").Click();

		page.WaitForAssertion(() => Assert.Contains("changed", page.Find("[data-testid=alert-notice]").TextContent, StringComparison.Ordinal));
		page.WaitForAssertion(() => Assert.Contains("Resolved", page.Find("[data-testid=alert-status]").TextContent, StringComparison.Ordinal));
		Assert.Empty(page.FindAll("[data-testid=action-acknowledge]"));
	}

	[Fact]
	public void AnAction_ThatFails_SaysSoAndCanBeTriedAgain()
	{
		IRenderedComponent<AlertDetailPage> page = OpenAsResponder();
		Api.Waits(nameof(IOpsRotaPlusApiClient.AcknowledgeAlertAsync), _ => Task.FromException<object>(new HttpRequestException("no route")));

		page.Find("[data-testid=action-acknowledge]").Click();

		page.WaitForAssertion(() => Assert.Contains("could not be reached", page.Find("[data-testid=alert-notice]").TextContent, StringComparison.Ordinal));
		Assert.False(page.Find("[data-testid=action-acknowledge]").HasAttribute("disabled"));
	}

	[Fact]
	public void Detail_OfAnUnknownAlert_SaysItIsNotThere()
	{
		Api.Returns(GET, FakeApi.Answer<AlertDetailsResponse>(null, HttpStatusCode.NotFound));

		IRenderedComponent<AlertDetailPage> page = Open();

		page.WaitForAssertion(() => Assert.Contains("Not found", page.Find("[data-testid=ui-state]").TextContent, StringComparison.Ordinal));
	}

	private static AlertHistoryEntryResponse History(string kind, Guid? actor = null, string? detail = null)
		=> new() { Kind = kind, RunNumber = 1, ActorUserId = actor, Detail = detail, RecordedAt = Now };

	private IRenderedComponent<AlertDetailPage> Open() => Render<AlertDetailPage>(parameters => parameters.Add(static page => page.Id, _id));

	private IRenderedComponent<AlertDetailPage> OpenAsResponder()
	{
		Grant(OpsRotaPlusApiPolicyNames.READ, OpsRotaPlusApiPolicyNames.RESPOND);
		Returns(Alert(_id));
		IRenderedComponent<AlertDetailPage> page = Open();
		page.WaitForAssertion(() => page.Find("[data-testid=action-acknowledge]"));
		return page;
	}

	private void Returns(AlertResponse alert, params AlertHistoryEntryResponse[] history)
		=> Api.Returns(GET, FakeApi.Answer(new AlertDetailsResponse { Alert = alert, History = history }));

	private IReadOnlyList<object?> Sent(string member) => Api.Calls.Last(call => call.Name == member).Arguments;
}
