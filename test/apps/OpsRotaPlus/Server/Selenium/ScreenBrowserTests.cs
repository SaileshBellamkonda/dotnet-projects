// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Alerts;
using GoldBull.OpsRotaPlus.Store;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Apps.OpsRotaPlus.Server.Selenium;

[Collection(nameof(SeleniumOpsRotaPlusCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "The test resumes on the context of the test.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "ServiceHost.SendAsync disposes the request it sends.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test classes must be public.")]
public sealed class ScreenBrowserTests(DatabaseFixture database)
{
	[Fact]
	public async Task AUserSignsInAndAcknowledgesAnAlertOnAPhone_AndNobodyElseIsPaged()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await using BrowsedHost host = await BrowsedHost.StartAsync(database);
		IOpsRotaPlusDataOperations data = host.Service.Services.GetRequiredService<IOpsRotaPlusDataOperations>();
		Guid second = await data.CreateUserAsync(new UserCreateRequest { UserId = "bob", Email = "bob@example.test" }, cancellationToken);
		_ = await data.CreateEscalationMatrixAsync(
			new EscalationMatrixCreateRequest { AssignmentGroupId = host.Service.AssignmentGroupId, Level = 2, DelaySeconds = 60, TargetUserId = second, NotificationType = NotificationType.Email },
			cancellationToken);
		await OpenAlertAsync(host);
		_ = await ServiceHost.WaitForAsync(() => Task.FromResult(host.Email.Sent.Count), static count => count > 0);

		using PhoneBrowser phone = new();
		phone.Open(new Uri(host.Address, "/opsrotaplus/alerts"));
		phone.ClickUntil(By.CssSelector("[data-testid='alert-card'] a"), static driver => driver.FindElements(PhoneBrowser.TestId("action-acknowledge")).Count > 0);
		Assert.Empty(phone.TooWide());
		phone.ClickUntil(
			PhoneBrowser.TestId("action-acknowledge"),
			static driver => driver.FindElement(PhoneBrowser.TestId("alert-status")).Text.Contains("Acknowledged", StringComparison.Ordinal));
		Assert.Empty(phone.TooWide());

		Alert alert = Assert.Single(await host.Service.AlertsAsync());
		Assert.Equal(AlertStatus.Acknowledged, alert.Status);
		Assert.Equal(host.Service.UserId, alert.AcknowledgedBy?.UserId);
		// The run that would have paged the second level has ended.
		_ = await ServiceHost.WaitForAsync(
			() => host.Service.RunsAsync("OpsRotaPlus/Escalate"),
			static runs => runs.Count == 1 && runs[0].Status == GoldBull.Workflow.WorkflowStatus.Completed);
		Assert.Single(host.Email.Sent);
	}

	[Theory]
	[InlineData("/opsrotaplus", "oncall-group")]
	[InlineData("/opsrotaplus/alerts", "alert-card")]
	[InlineData("/opsrotaplus/schedule", "override-save")]
	[InlineData("/opsrotaplus/escalation-levels", "level-save")]
	[InlineData("/opsrotaplus/sla-targets", "sla-save")]
	[InlineData("/opsrotaplus/automation-rules", "rule-save")]
	[InlineData("/opsrotaplus/people", "person-row")]
	[InlineData("/opsrotaplus/calendar-feeds", "feed-create")]
	public async Task AScreen_FitsAPhone(string path, string content)
	{
		await using BrowsedHost host = await BrowsedHost.StartAsync(database);
		await OpenAlertAsync(host);
		_ = await ServiceHost.WaitForAsync(host.Service.AlertsAsync, static alerts => alerts.Count == 1);

		using PhoneBrowser phone = new();
		phone.Open(new Uri(host.Address, path));
		// Something that is rendered only once the screen has loaded, so that what is measured is not the loading state.
		_ = phone.WaitFor(PhoneBrowser.TestId(content));

		Assert.Empty(phone.TooWide());
	}

	[Fact]
	public async Task TheAddressOfANewFeed_CanBeCopiedOnAPhone()
	{
		await using BrowsedHost host = await BrowsedHost.StartAsync(database);
		using PhoneBrowser phone = new();
		phone.Open(new Uri(host.Address, "/opsrotaplus/calendar-feeds"));
		phone.ClickUntil(PhoneBrowser.TestId("feed-create"), static driver => driver.FindElements(PhoneBrowser.TestId("feed-address")).Count > 0);
		string address = phone.Value(PhoneBrowser.TestId("feed-address"));
		Assert.StartsWith("https://oncall.example.test/opsrotaplus/v1/calendar/", address, StringComparison.Ordinal);
		Assert.Empty(phone.TooWide());
		phone.AllowClipboard(host.Address);

		phone.WaitFor(PhoneBrowser.TestId("copy-button")).Click();

		phone.WaitUntil(() => phone.Clipboard() == address);
	}

	private static async Task OpenAlertAsync(BrowsedHost host)
	{
		using HttpClient sender = host.Client();
		using HttpRequestMessage delivery = Deliveries.Bearer("alertmanager", Deliveries.Alertmanager("phone"), ServerFactory.HOOK_TOKEN);
		using HttpResponseMessage answer = await sender.SendAsync(delivery, TestContext.Current.CancellationToken);
		answer.EnsureSuccessStatusCode();
	}
}
