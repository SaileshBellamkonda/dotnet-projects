// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Ui.Pages;

namespace GoldBull.OpsRotaPlus.Ui;

/// <summary>The screen of the automation rules, which is for administrators.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AutomationRulePageTests : OpsRotaPlusUiTestContext
{
	private const string LIST = nameof(IOpsRotaPlusApiClient.ListAutomationRulesAsync);

	private const string CREATE = nameof(IOpsRotaPlusApiClient.CreateAutomationRuleAsync);

	private const string UPDATE = nameof(IOpsRotaPlusApiClient.UpdateAutomationRuleAsync);

	[Fact]
	public void WithoutTheAdminPolicy_NothingIsReadOrOffered()
	{
		Grant(OpsRotaPlusApiPolicyNames.READ, OpsRotaPlusApiPolicyNames.MANAGE);

		IRenderedComponent<AutomationRulePage> page = Render<AutomationRulePage>();

		page.WaitForAssertion(() => Assert.Contains("Access denied", page.Markup, StringComparison.Ordinal));
		Assert.Empty(page.FindAll("[data-testid=rule-save]"));
		Assert.DoesNotContain(Api.Calls, static call => call.Name == LIST);
	}

	[Fact]
	public void Rules_AreListedInTheirOrder_AndThePageSaysWhichWorkflowsRun()
	{
		Returns(Rule(2, "restart the service"), Rule(1, "clean the disk"));

		IRenderedComponent<AutomationRulePage> page = Open();

		page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("[data-testid=rule-row]").Count));
		Assert.Contains("clean the disk", page.FindAll("[data-testid=rule-row]")[0].TextContent, StringComparison.Ordinal);
		Assert.Contains("Only workflows that the host allows run", page.Find("[data-testid=rule-about]").TextContent, StringComparison.Ordinal);
	}

	[Fact]
	public void ARule_IsAdded()
	{
		Returns();
		IRenderedComponent<AutomationRulePage> page = Open();
		page.WaitForAssertion(() => page.Find("[data-testid=rule-save]"));

		page.Find("[data-testid=rule-description]").Change("clean the disk");
		page.Find("[data-testid=rule-order]").Change("5");
		page.Find("[data-testid=rule-config]").Change("""{"name":"Cleanup"}""");
		page.Find("[data-testid=rule-save]").Click();

		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == CREATE));
		CreateAutomationRuleRequest sent = (CreateAutomationRuleRequest)Api.Calls.Single(static call => call.Name == CREATE).Arguments[0]!;
		Assert.Equal(("clean the disk", 5, "Workflow", true), (sent.Description, sent.Order, sent.Tool, sent.IsActive));
		Assert.Null(sent.Conditions);
		Assert.Equal("""{"name":"Cleanup"}""", sent.ToolConfig!.ToJsonString());
	}

	[Theory]
	[InlineData("x", "{}", "{}", "whole number")]
	[InlineData("1", "[]", "{}", "condition")]
	[InlineData("1", "{}", "{", "settings")]
	public void WhatCannotBeRead_IsRefusedBeforeSending(string order, string conditions, string config, string words)
	{
		Returns();
		IRenderedComponent<AutomationRulePage> page = Open();
		page.WaitForAssertion(() => page.Find("[data-testid=rule-save]"));

		page.Find("[data-testid=rule-order]").Change(order);
		page.Find("[data-testid=rule-conditions]").Change(conditions);
		page.Find("[data-testid=rule-config]").Change(config);
		page.Find("[data-testid=rule-save]").Click();

		page.WaitForAssertion(() => Assert.Contains(words, page.Find("[data-testid=notice]").TextContent, StringComparison.Ordinal));
		Assert.DoesNotContain(Api.Calls, static call => call.Name == CREATE);
	}

	[Fact]
	public void Changing_SendsTheNewValuesAndClearsAnEmptiedDescription()
	{
		AutomationRuleResponse rule = Rule(1, "clean the disk");
		Returns(rule);
		IRenderedComponent<AutomationRulePage> page = Open();
		page.WaitForAssertion(() => page.Find("[data-testid=rule-edit]"));

		page.Find("[data-testid=rule-edit]").Click();
		page.Find("[data-testid=rule-description]").Change(string.Empty);
		page.Find("[data-testid=rule-active]").Change(false);
		page.Find("[data-testid=rule-save]").Click();

		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == UPDATE));
		object?[] arguments = [.. Api.Calls.Single(static call => call.Name == UPDATE).Arguments];
		UpdateAutomationRuleRequest sent = (UpdateAutomationRuleRequest)arguments[1]!;
		Assert.Equal(rule.Id, arguments[0]);
		Assert.True(sent.ClearDescription);
		Assert.False(sent.IsActive);
	}

	private static AutomationRuleResponse Rule(int order, string description)
		=> new()
		{
			Id = Guid.NewGuid(),
			Description = description,
			Order = order,
			Conditions = new JsonObject { ["true"] = new JsonArray() },
			Tool = "Workflow",
			ToolConfig = new JsonObject { ["name"] = "Cleanup" },
			Metadata = new JsonObject(),
			IsActive = true,
			CreatedAt = Now,
			UpdatedAt = Now
		};

	private void Returns(params AutomationRuleResponse[] rules) => Api.Returns(LIST, FakeApi.Items(rules));

	private IRenderedComponent<AutomationRulePage> Open()
	{
		Grant(OpsRotaPlusApiPolicyNames.READ, OpsRotaPlusApiPolicyNames.ADMIN);
		return Render<AutomationRulePage>();
	}
}
