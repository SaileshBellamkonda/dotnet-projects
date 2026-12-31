// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Ui.Pages;

namespace GoldBull.OpsRotaPlus.Ui;

/// <summary>The editor of escalation levels: one target per level, and what an action allows.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EscalationLevelPageTests : OpsRotaPlusUiTestContext
{
	private const string CREATE = nameof(IOpsRotaPlusApiClient.CreateEscalationLevelAsync);

	private const string UPDATE = nameof(IOpsRotaPlusApiClient.UpdateEscalationLevelAsync);

	private static readonly Guid _peopleId = Guid.Parse("33333333-2222-3333-4444-555555555555");

	[Fact]
	public void Levels_AreShownInOrderWithTheirTargets()
	{
		Returns(
			Level(3, "Reassign", groupId: GroupId),
			Level(1, "Notify", userId: BobId),
			Level(2, "Notify", onCall: true));

		IRenderedComponent<EscalationLevelPage> page = Render<EscalationLevelPage>();

		page.WaitForAssertion(() => Assert.Equal(3, page.FindAll("[data-testid=level-row]").Count));
		string[] rows = [.. page.FindAll("[data-testid=level-row]").Select(static row => row.TextContent)];
		Assert.Contains("Bob Roe", rows[0], StringComparison.Ordinal);
		Assert.Contains("on call", rows[1], StringComparison.Ordinal);
		Assert.Contains("network", rows[2], StringComparison.Ordinal);
		Assert.Equal(GroupId, Api.Calls.First(static call => call.Name == nameof(IOpsRotaPlusApiClient.ListEscalationLevelsAsync)).Arguments[0]);
	}

	[Fact]
	public void WithoutTheManagePolicy_NothingCanBeChanged()
	{
		Returns(Level(1, "Notify", userId: BobId));

		IRenderedComponent<EscalationLevelPage> page = Render<EscalationLevelPage>();

		page.WaitForAssertion(() => Assert.Single(page.FindAll("[data-testid=level-row]")));
		Assert.Empty(page.FindAll("[data-testid=level-save], [data-testid=level-edit], [data-testid=level-remove]"));
	}

	[Fact]
	public void ANotifyLevel_IsAddedWithExactlyOneTarget()
	{
		IRenderedComponent<EscalationLevelPage> page = Open();

		Fill(page, "1", "300");
		page.Find("[data-testid=level-target]").Change("user");
		page.Find("[data-testid=level-user]").Change(BobId.ToString());
		page.Find("[data-testid=level-channel]").Change("Email");
		page.Find("[data-testid=level-conditions]").Change("""{"==":[1,1]}""");
		page.Find("[data-testid=level-save]").Click();

		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == CREATE));
		CreateEscalationLevelRequest sent = (CreateEscalationLevelRequest)Api.Calls.Single(static call => call.Name == CREATE).Arguments[0]!;
		Assert.Equal(GroupId, sent.AssignmentGroupId);
		Assert.Equal((1, 300, "Notify", "Email"), (sent.Level, sent.DelaySeconds, sent.Action, sent.NotificationType));
		Assert.Equal(BobId, sent.TargetUserId);
		Assert.Null(sent.TargetGroupId);
		Assert.False(sent.TargetOnCall);
		Assert.True(sent.IsActive);
		Assert.Equal("""{"==":[1,1]}""", sent.Conditions!.ToJsonString());
	}

	[Fact]
	public void OnCall_IsNotOfferedForReassign_WhichHandsOverToAnAssignmentGroup()
	{
		IRenderedComponent<EscalationLevelPage> page = Open();

		Assert.Equal(["user", "group", "oncall"], Options(page, "level-target"));
		page.Find("[data-testid=level-target]").Change("group");
		Assert.Equal(["", _peopleId.ToString()], Options(page, "level-group"));

		page.Find("[data-testid=level-action]").Change("Reassign");

		Assert.Equal(["group"], Options(page, "level-target"));
		Assert.Equal(["", GroupId.ToString()], Options(page, "level-group"));
		Assert.Empty(page.FindAll("[data-testid=level-channel]"));
	}

	[Theory]
	[InlineData("Email", "{", "JSON object")]
	[InlineData("Email", "[1]", "JSON object")]
	[InlineData("", "", "channel")]
	public void WhatTheApiWouldNotTake_IsRefusedBeforeSending(string channel, string conditions, string words)
	{
		IRenderedComponent<EscalationLevelPage> page = Open();

		Fill(page, "1", "300");
		page.Find("[data-testid=level-target]").Change("oncall");
		page.Find("[data-testid=level-channel]").Change(channel);
		page.Find("[data-testid=level-conditions]").Change(conditions);
		page.Find("[data-testid=level-save]").Click();

		page.WaitForAssertion(() => Assert.Contains(words, page.Find("[data-testid=notice]").TextContent, StringComparison.Ordinal));
		Assert.DoesNotContain(Api.Calls, static call => call.Name == CREATE);
	}

	[Theory]
	[InlineData("0", "300")]
	[InlineData("1", "0")]
	[InlineData("x", "300")]
	public void ALevelOrADelayBelowOne_IsRefused(string level, string delay)
	{
		IRenderedComponent<EscalationLevelPage> page = Open();

		Fill(page, level, delay);
		page.Find("[data-testid=level-save]").Click();

		page.WaitForAssertion(() => Assert.Contains("at least 1", page.Find("[data-testid=notice]").TextContent, StringComparison.Ordinal));
		Assert.DoesNotContain(Api.Calls, static call => call.Name == CREATE);
	}

	[Fact]
	public void Editing_ReplacesTheTargetByExactlyOneOther()
	{
		Grant(OpsRotaPlusApiPolicyNames.READ, OpsRotaPlusApiPolicyNames.MANAGE);
		EscalationLevelResponse level = Level(2, "Notify", userId: BobId);
		Returns(level);
		IRenderedComponent<EscalationLevelPage> page = Render<EscalationLevelPage>();
		page.WaitForAssertion(() => page.Find("[data-testid=level-edit]"));

		page.Find("[data-testid=level-edit]").Click();
		Assert.Equal("2", page.Find("[data-testid=level-number]").GetAttribute("value"));
		page.Find("[data-testid=level-target]").Change("oncall");
		page.Find("[data-testid=level-save]").Click();

		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == UPDATE));
		object?[] arguments = [.. Api.Calls.Single(static call => call.Name == UPDATE).Arguments];
		UpdateEscalationLevelRequest sent = (UpdateEscalationLevelRequest)arguments[1]!;
		Assert.Equal(level.Id, arguments[0]);
		Assert.True(sent.TargetOnCall);
		Assert.True(sent.ClearTargetUserId);
		Assert.True(sent.ClearTargetGroupId);
		Assert.Null(sent.TargetUserId);
		Assert.DoesNotContain(Api.Calls, static call => call.Name == CREATE);
	}

	[Fact]
	public void Removing_AsksFirst()
	{
		Grant(OpsRotaPlusApiPolicyNames.READ, OpsRotaPlusApiPolicyNames.MANAGE);
		Returns(Level(1, "Notify", userId: BobId));
		IRenderedComponent<EscalationLevelPage> page = Render<EscalationLevelPage>();
		page.WaitForAssertion(() => page.Find("[data-testid=level-remove]"));

		page.Find("[data-testid=level-remove]").Click();
		Assert.DoesNotContain(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.DeleteEscalationLevelAsync));
		page.Find("[data-testid=level-remove-confirm]").Click();

		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.DeleteEscalationLevelAsync)));
	}

	[Fact]
	public void ARefusal_ShowsTheReasonOfTheApi()
	{
		Api.Returns(CREATE, FakeApi.Refused<CreatedResponse>(HttpStatusCode.Conflict, """{"title":"The group already has this level."}"""));
		IRenderedComponent<EscalationLevelPage> page = Open();

		Fill(page, "1", "300");
		page.Find("[data-testid=level-target]").Change("oncall");
		page.Find("[data-testid=level-channel]").Change("Sms");
		page.Find("[data-testid=level-save]").Click();

		page.WaitForAssertion(() => Assert.Contains("already has this level", page.Find("[data-testid=notice]").TextContent, StringComparison.Ordinal));
	}

	private static string?[] Options(IRenderedComponent<EscalationLevelPage> page, string testId)
		=> [.. page.FindAll($"[data-testid={testId}] option").Select(static option => option.GetAttribute("value"))];

	private static void Fill(IRenderedComponent<EscalationLevelPage> page, string level, string delay)
	{
		page.Find("[data-testid=level-number]").Change(level);
		page.Find("[data-testid=level-delay]").Change(delay);
	}

	private static EscalationLevelResponse Level(int level, string action, Guid? userId = null, Guid? groupId = null, bool onCall = false)
		=> new()
		{
			Id = Guid.NewGuid(),
			AssignmentGroupId = GroupId,
			Level = level,
			DelaySeconds = 60,
			Action = action,
			TargetUserId = userId,
			TargetGroupId = groupId,
			TargetOnCall = onCall,
			NotificationType = action == "Notify" ? "Email" : null,
			Conditions = new JsonObject { ["true"] = new JsonArray() },
			IsActive = true,
			CreatedAt = Now,
			UpdatedAt = Now
		};

	private void Returns(params EscalationLevelResponse[] levels)
		=> Api.Returns(nameof(IOpsRotaPlusApiClient.ListEscalationLevelsAsync), FakeApi.Items(levels))
			.Returns(nameof(IOpsRotaPlusApiClient.ListGroupsAsync),
				FakeApi.Items(new GroupResponse { Id = _peopleId, Name = "operators", Metadata = new JsonObject(), IsActive = true, CreatedAt = Now, UpdatedAt = Now }));

	private IRenderedComponent<EscalationLevelPage> Open()
	{
		Grant(OpsRotaPlusApiPolicyNames.READ, OpsRotaPlusApiPolicyNames.MANAGE);
		Returns();
		IRenderedComponent<EscalationLevelPage> page = Render<EscalationLevelPage>();
		page.WaitForAssertion(() => page.Find("[data-testid=level-save]"));
		return page;
	}
}
