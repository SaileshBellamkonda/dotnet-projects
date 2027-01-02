// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.OpsRotaPlus.Ui.Pages;

namespace GoldBull.OpsRotaPlus.Ui;

/// <summary>The editor of SLA targets.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SlaTargetPageTests : OpsRotaPlusUiTestContext
{
	private const string CREATE = nameof(IOpsRotaPlusApiClient.CreateSlaTargetAsync);

	private const string UPDATE = nameof(IOpsRotaPlusApiClient.UpdateSlaTargetAsync);

	[Fact]
	public void Targets_AreListed_AndThePageSaysWhatTheyDoAndTheLimits()
	{
		Returns(Target("High", 240, 80));

		IRenderedComponent<SlaTargetPage> page = Open();

		page.WaitForAssertion(() => Assert.Single(page.FindAll("[data-testid=sla-row]")));
		string row = page.Find("[data-testid=sla-row]").TextContent;
		Assert.Contains("network", row, StringComparison.Ordinal);
		Assert.Contains("High", row, StringComparison.Ordinal);
		Assert.Contains("240 minutes", row, StringComparison.Ordinal);
		Assert.Contains("80 %", row, StringComparison.Ordinal);
		string about = page.Find("[data-testid=sla-about]").TextContent;
		Assert.Contains("stays quiet", about, StringComparison.Ordinal);
		Assert.Contains("acknowledged later or refreshed", about, StringComparison.Ordinal);
		Assert.Contains("at least 1", page.Find("[data-testid=sla-limits]").TextContent, StringComparison.Ordinal);
		Assert.Contains("1 to 99", page.Find("[data-testid=sla-limits]").TextContent, StringComparison.Ordinal);
	}

	[Fact]
	public void WithoutTheManagePolicy_NothingCanBeChanged()
	{
		Returns(Target("High", 240, null));

		IRenderedComponent<SlaTargetPage> page = Render<SlaTargetPage>();

		page.WaitForAssertion(() => Assert.Single(page.FindAll("[data-testid=sla-row]")));
		Assert.Empty(page.FindAll("[data-testid=sla-save], [data-testid=sla-edit], [data-testid=sla-remove]"));
	}

	[Fact]
	public void ATarget_IsAdded()
	{
		Returns();
		IRenderedComponent<SlaTargetPage> page = Open();
		page.WaitForAssertion(() => page.Find("[data-testid=sla-save]"));

		page.Find("[data-testid=sla-severity]").Change("Critical");
		page.Find("[data-testid=sla-minutes]").Change("60");
		page.Find("[data-testid=sla-save]").Click();

		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == CREATE));
		CreateSlaTargetRequest sent = (CreateSlaTargetRequest)Api.Calls.Single(static call => call.Name == CREATE).Arguments[0]!;
		Assert.Equal((GroupId, "Critical", 60), (sent.AssignmentGroupId, sent.Severity, sent.ResolveMinutes));
		Assert.Null(sent.WarnPercent);
		Assert.True(sent.IsActive);
	}

	[Theory]
	[InlineData("0", "", "at least 1")]
	[InlineData("", "", "at least 1")]
	[InlineData("60", "100", "1 to 99")]
	[InlineData("60", "0", "1 to 99")]
	public void WhatIsOutsideTheLimits_IsRefusedBeforeSending(string minutes, string percent, string words)
	{
		Returns();
		IRenderedComponent<SlaTargetPage> page = Open();
		page.WaitForAssertion(() => page.Find("[data-testid=sla-save]"));

		page.Find("[data-testid=sla-minutes]").Change(minutes);
		page.Find("[data-testid=sla-warn]").Change(percent);
		page.Find("[data-testid=sla-save]").Click();

		page.WaitForAssertion(() => Assert.Contains(words, page.Find("[data-testid=notice]").TextContent, StringComparison.Ordinal));
		Assert.DoesNotContain(Api.Calls, static call => call.Name == CREATE);
	}

	[Fact]
	public void Changing_SendsTheNewValuesAndClearsAnEmptiedWarning()
	{
		SlaTargetResponse target = Target("High", 240, 80);
		Returns(target);
		IRenderedComponent<SlaTargetPage> page = Open();
		page.WaitForAssertion(() => page.Find("[data-testid=sla-edit]"));

		page.Find("[data-testid=sla-edit]").Click();
		page.Find("[data-testid=sla-minutes]").Change("30");
		page.Find("[data-testid=sla-warn]").Change(string.Empty);
		page.Find("[data-testid=sla-save]").Click();

		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == UPDATE));
		object?[] arguments = [.. Api.Calls.Single(static call => call.Name == UPDATE).Arguments];
		UpdateSlaTargetRequest sent = (UpdateSlaTargetRequest)arguments[1]!;
		Assert.Equal(target.Id, arguments[0]);
		Assert.Equal(30, sent.ResolveMinutes);
		Assert.True(sent.ClearWarnPercent);
		Assert.Null(sent.WarnPercent);
	}

	[Fact]
	public void Removing_AsksFirst()
	{
		Returns(Target("Low", 600, null));
		IRenderedComponent<SlaTargetPage> page = Open();
		page.WaitForAssertion(() => page.Find("[data-testid=sla-remove]"));

		page.Find("[data-testid=sla-remove]").Click();
		page.Find("[data-testid=sla-remove-confirm]").Click();

		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.DeleteSlaTargetAsync)));
	}

	[Fact]
	public void ARefusal_ShowsTheReasonOfTheApi()
	{
		Returns();
		Api.Returns(CREATE, FakeApi.Refused<CreatedResponse>(
			HttpStatusCode.Conflict, """{"title":"The group already has an active SLA target for the severity."}"""));
		IRenderedComponent<SlaTargetPage> page = Open();
		page.WaitForAssertion(() => page.Find("[data-testid=sla-save]"));

		page.Find("[data-testid=sla-minutes]").Change("60");
		page.Find("[data-testid=sla-save]").Click();

		page.WaitForAssertion(() => Assert.Contains("already has an active SLA target", page.Find("[data-testid=notice]").TextContent, StringComparison.Ordinal));
	}

	private static SlaTargetResponse Target(string severity, int minutes, int? warn)
		=> new()
		{
			Id = Guid.NewGuid(),
			AssignmentGroupId = GroupId,
			Severity = severity,
			ResolveMinutes = minutes,
			WarnPercent = warn,
			IsActive = true,
			CreatedAt = Now,
			UpdatedAt = Now
		};

	private void Returns(params SlaTargetResponse[] targets)
		=> Api.Returns(nameof(IOpsRotaPlusApiClient.ListSlaTargetsAsync), FakeApi.Items(targets));

	private IRenderedComponent<SlaTargetPage> Open()
	{
		Grant(OpsRotaPlusApiPolicyNames.READ, OpsRotaPlusApiPolicyNames.MANAGE);
		return Render<SlaTargetPage>();
	}
}
