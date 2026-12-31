// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Ui.Pages;

namespace GoldBull.OpsRotaPlus.Ui;

/// <summary>The screen of users, groups of people and assignment groups.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PeoplePageTests : OpsRotaPlusUiTestContext
{
	private static readonly Guid _peopleId = Guid.Parse("33333333-2222-3333-4444-555555555555");

	[Fact]
	public void ThePage_ListsThemAll_AndSaysHowSomeoneComesBack()
	{
		IRenderedComponent<PeoplePage> page = Open();

		page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("[data-testid=person-row]").Count));
		page.WaitForAssertion(() => Assert.Single(page.FindAll("[data-testid=group-row]")));
		page.WaitForAssertion(() => Assert.Single(page.FindAll("[data-testid=assignment-row]")));
		string about = page.Find("[data-testid=people-about]").TextContent;
		Assert.Contains("active", about, StringComparison.Ordinal);
		Assert.Contains("by the API with the id", about, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(new[] { OpsRotaPlusApiPolicyNames.READ }, false, false)]
	[InlineData(new[] { OpsRotaPlusApiPolicyNames.READ, OpsRotaPlusApiPolicyNames.MANAGE }, false, true)]
	[InlineData(new[] { OpsRotaPlusApiPolicyNames.READ, OpsRotaPlusApiPolicyNames.ADMIN }, true, false)]
	public void UsersNeedAdmin_AndGroupsNeedManage(string[] policies, bool users, bool groups)
	{
		Grant(policies);
		Returns();

		IRenderedComponent<PeoplePage> page = Render<PeoplePage>();

		page.WaitForAssertion(() => Assert.Single(page.FindAll("[data-testid=group-row]")));
		page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("[data-testid=person-row]").Count));
		Assert.Equal(users, page.FindAll("[data-testid=person-save]").Count > 0);
		Assert.Equal(users, page.FindAll("[data-testid=person-deactivate]").Count > 0);
		Assert.Equal(groups, page.FindAll("[data-testid=group-save]").Count > 0);
		Assert.Equal(groups, page.FindAll("[data-testid=assignment-save]").Count > 0);
	}

	[Fact]
	public void Deactivating_WarnsOfWhatStillNamesThePerson_AndDoesNotDelete()
	{
		Api.Returns(nameof(IOpsRotaPlusApiClient.ListEscalationLevelsAsync), FakeApi.Items(Level(2, AliceId), Level(3, BobId)))
			.Returns(nameof(IOpsRotaPlusApiClient.ListShiftsAsync), FakeApi.Items(Shift(AliceId)))
			.Returns(nameof(IOpsRotaPlusApiClient.ListOverridesAsync), FakeApi.Items(Override(AliceId), Override(BobId)));
		IRenderedComponent<PeoplePage> page = Open();
		page.WaitForAssertion(() => page.Find("[data-testid=person-deactivate]"));

		page.Find("[data-testid=person-deactivate]").Click();

		page.WaitForAssertion(() => Assert.Contains("Level 2 of network", page.Find("[data-testid=person-warning]").TextContent, StringComparison.Ordinal));
		string warning = page.Find("[data-testid=person-warning]").TextContent;
		Assert.DoesNotContain("Level 3", warning, StringComparison.Ordinal);
		Assert.Contains("1 coming shift", warning, StringComparison.Ordinal);
		Assert.Contains("1 coming override", warning, StringComparison.Ordinal);
		Assert.Equal(AliceId, Api.Calls.Single(static call => call.Name == nameof(IOpsRotaPlusApiClient.ListShiftsAsync)).Arguments[1]);
		Assert.Equal(new DateTimeOffset(Now), Api.Calls.Single(static call => call.Name == nameof(IOpsRotaPlusApiClient.ListShiftsAsync)).Arguments[2]);

		page.Find("[data-testid=person-deactivate-confirm]").Click();

		page.WaitForAssertion(() => Assert.Contains(AliceId.ToString(), page.Find("[data-testid=notice]").TextContent, StringComparison.Ordinal));
		object?[] arguments = [.. Api.Calls.Single(static call => call.Name == nameof(IOpsRotaPlusApiClient.UpdateUserAsync)).Arguments];
		Assert.Equal(AliceId, arguments[0]);
		Assert.False(((UpdateUserRequest)arguments[1]!).IsActive);
		Assert.DoesNotContain(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.DeleteUserAsync));
	}

	[Fact]
	public void WhenTheWarningCannotBeRead_ItSaysSo()
	{
		Api.Returns(nameof(IOpsRotaPlusApiClient.ListShiftsAsync), FakeApi.Answer<ListResponse<ShiftResponse>>(null, HttpStatusCode.ServiceUnavailable));
		IRenderedComponent<PeoplePage> page = Open();
		page.WaitForAssertion(() => page.Find("[data-testid=person-deactivate]"));

		page.Find("[data-testid=person-deactivate]").Click();

		page.WaitForAssertion(() => Assert.Contains("could not be checked", page.Find("[data-testid=person-warning]").TextContent, StringComparison.Ordinal));
	}

	[Fact]
	public void APerson_IsAddedAndChanged()
	{
		IRenderedComponent<PeoplePage> page = Open();
		page.WaitForAssertion(() => page.Find("[data-testid=person-save]"));

		page.Find("[data-testid=person-userid]").Change("carol");
		page.Find("[data-testid=person-name]").Change("Carol Poe");
		page.Find("[data-testid=person-email]").Change("carol@example.com");
		page.Find("[data-testid=person-save]").Click();

		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.CreateUserAsync)));
		CreateUserRequest sent = (CreateUserRequest)Api.Calls.Single(static call => call.Name == nameof(IOpsRotaPlusApiClient.CreateUserAsync)).Arguments[0]!;
		Assert.Equal(("carol", "Carol Poe", "carol@example.com", true), (sent.UserId, sent.FullName, sent.Email, sent.IsActive));
		Assert.Null(sent.Phone);

		page.WaitForAssertion(() => page.Find("[data-testid=person-edit]"));
		page.Find("[data-testid=person-edit]").Click();
		page.Find("[data-testid=person-name]").Change(string.Empty);
		page.Find("[data-testid=person-save]").Click();

		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.UpdateUserAsync)));
		UpdateUserRequest changed = (UpdateUserRequest)Api.Calls.Single(static call => call.Name == nameof(IOpsRotaPlusApiClient.UpdateUserAsync)).Arguments[1]!;
		Assert.True(changed.ClearFullName);
		Assert.True(changed.ClearPhone);
		Assert.Null(changed.IsActive);
	}

	[Fact]
	public void Members_AreShownAddedAndTakenOut()
	{
		Api.Returns(nameof(IOpsRotaPlusApiClient.ListGroupUsersAsync), FakeApi.Items(Person(AliceId, "Alice Doe")));
		IRenderedComponent<PeoplePage> page = Open();
		page.WaitForAssertion(() => page.Find("[data-testid=group-members]"));

		page.Find("[data-testid=group-members]").Click();
		page.WaitForAssertion(() => Assert.Single(page.FindAll("[data-testid=member-row]")));
		page.Find("[data-testid=member-choice]").Change(BobId.ToString());
		page.Find("[data-testid=member-add]").Click();
		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.AddGroupUserAsync)));
		page.Find("[data-testid=member-remove]").Click();
		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.RemoveGroupUserAsync)));

		Assert.Equal([_peopleId, BobId], Api.Calls.Single(static call => call.Name == nameof(IOpsRotaPlusApiClient.AddGroupUserAsync)).Arguments.Take(2).Cast<Guid>());
		Assert.Equal([_peopleId, AliceId], Api.Calls.Single(static call => call.Name == nameof(IOpsRotaPlusApiClient.RemoveGroupUserAsync)).Arguments.Take(2).Cast<Guid>());
	}

	[Fact]
	public void GroupsAndAssignmentGroups_AreAddedAndSwitchedOff()
	{
		IRenderedComponent<PeoplePage> page = Open();
		page.WaitForAssertion(() => page.Find("[data-testid=assignment-save]"));

		page.Find("[data-testid=group-name]").Change("leads");
		page.Find("[data-testid=group-save]").Click();
		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.CreateGroupAsync)));
		page.Find("[data-testid=assignment-identifier]").Change("db");
		page.Find("[data-testid=assignment-name]").Change("databases");
		page.Find("[data-testid=assignment-save]").Click();
		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.CreateAssignmentGroupAsync)));
		page.WaitForAssertion(() => page.Find("[data-testid=group-deactivate]"));
		page.Find("[data-testid=group-deactivate]").Click();
		page.Find("[data-testid=group-deactivate-confirm]").Click();
		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.UpdateGroupAsync)));
		page.WaitForAssertion(() => page.Find("[data-testid=assignment-deactivate]"));
		page.Find("[data-testid=assignment-deactivate]").Click();
		page.Find("[data-testid=assignment-deactivate-confirm]").Click();
		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.UpdateAssignmentGroupAsync)));

		CreateAssignmentGroupRequest sent = (CreateAssignmentGroupRequest)Api.Calls.Single(static call => call.Name == nameof(IOpsRotaPlusApiClient.CreateAssignmentGroupAsync)).Arguments[0]!;
		Assert.Equal(("db", "databases"), (sent.GroupId, sent.GroupName));
		Assert.False(((UpdateGroupRequest)Api.Calls.Single(static call => call.Name == nameof(IOpsRotaPlusApiClient.UpdateGroupAsync)).Arguments[1]!).IsActive);
		Assert.DoesNotContain(Api.Calls, static call => call.Name is nameof(IOpsRotaPlusApiClient.DeleteGroupAsync) or nameof(IOpsRotaPlusApiClient.DeleteAssignmentGroupAsync));
	}

	[Theory]
	[InlineData("person-save", "account id and the e-mail")]
	[InlineData("group-save", "group a name")]
	[InlineData("assignment-save", "identifier and the name")]
	public void AnEntryWithoutWhatItNeeds_IsRefusedBeforeSending(string button, string words)
	{
		IRenderedComponent<PeoplePage> page = Open();
		page.WaitForAssertion(() => page.Find($"[data-testid={button}]"));

		page.Find($"[data-testid={button}]").Click();

		page.WaitForAssertion(() => Assert.Contains(words, page.Find("[data-testid=notice]").TextContent, StringComparison.Ordinal));
		Assert.DoesNotContain(Api.Calls, static call => call.Name.StartsWith("Create", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("group", "group-name", nameof(IOpsRotaPlusApiClient.UpdateGroupAsync), nameof(IOpsRotaPlusApiClient.DeleteGroupAsync))]
	[InlineData("assignment", "assignment-name", nameof(IOpsRotaPlusApiClient.UpdateAssignmentGroupAsync), nameof(IOpsRotaPlusApiClient.DeleteAssignmentGroupAsync))]
	public void AnEntry_IsChangedAndDeletedAfterAsking(string section, string name, string update, string delete)
	{
		IRenderedComponent<PeoplePage> page = Open();
		page.WaitForAssertion(() => page.Find($"[data-testid={section}-edit]"));

		page.Find($"[data-testid={section}-edit]").Click();
		page.Find($"[data-testid={name}]").Change("renamed");
		page.Find($"[data-testid={section}-save]").Click();
		page.WaitForAssertion(() => Assert.Single(Api.Calls, call => call.Name == update));
		page.WaitForAssertion(() => page.Find($"[data-testid={section}-delete]"));
		page.Find($"[data-testid={section}-delete]").Click();
		Assert.DoesNotContain(Api.Calls, call => call.Name == delete);
		page.Find($"[data-testid={section}-delete-confirm]").Click();

		page.WaitForAssertion(() => Assert.Single(Api.Calls, call => call.Name == delete));
	}

	[Fact]
	public void APerson_IsDeletedOnlyAfterAsking()
	{
		IRenderedComponent<PeoplePage> page = Open();
		page.WaitForAssertion(() => page.Find("[data-testid=person-delete]"));

		page.Find("[data-testid=person-delete]").Click();
		page.Find("[data-testid=person-delete-keep]").Click();
		Assert.DoesNotContain(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.DeleteUserAsync));
		page.Find("[data-testid=person-delete]").Click();
		page.Find("[data-testid=person-delete-confirm]").Click();

		page.WaitForAssertion(() => Assert.Single(Api.Calls, static call => call.Name == nameof(IOpsRotaPlusApiClient.DeleteUserAsync)));
	}

	[Fact]
	public void ListsThatCannotBeRead_SaySo()
	{
		Grant(OpsRotaPlusApiPolicyNames.READ);
		Api.Returns(nameof(IOpsRotaPlusApiClient.ListUsersAsync), FakeApi.Answer<ListResponse<UserResponse>>(null, HttpStatusCode.ServiceUnavailable))
			.Returns(nameof(IOpsRotaPlusApiClient.ListGroupsAsync), FakeApi.Answer<ListResponse<GroupResponse>>(null, HttpStatusCode.ServiceUnavailable))
			.Returns(nameof(IOpsRotaPlusApiClient.ListAssignmentGroupsAsync),
				FakeApi.Answer<ListResponse<AssignmentGroupResponse>>(null, HttpStatusCode.ServiceUnavailable));

		IRenderedComponent<PeoplePage> page = Render<PeoplePage>();

		page.WaitForAssertion(() => Assert.Equal(3, page.FindAll("[data-testid=ui-state]").Count));
	}

	private static EscalationLevelResponse Level(int level, Guid userId)
		=> new()
		{
			Id = Guid.NewGuid(),
			AssignmentGroupId = GroupId,
			Level = level,
			DelaySeconds = 60,
			Action = "Notify",
			TargetUserId = userId,
			TargetOnCall = false,
			Conditions = new JsonObject(),
			IsActive = true,
			CreatedAt = Now,
			UpdatedAt = Now
		};

	private static ShiftResponse Shift(Guid userId)
		=> new()
		{
			Id = Guid.NewGuid(),
			AssignmentGroupId = GroupId,
			UserId = userId,
			Priority = 1,
			StartTime = Now,
			EndTime = Now.AddHours(8),
			IsVirtual = false,
			Metadata = new JsonObject(),
			CreatedAt = Now,
			UpdatedAt = Now
		};

	private static OverrideResponse Override(Guid userId)
		=> new() { Id = Guid.NewGuid(), AssignmentGroupId = GroupId, UserId = userId, StartTime = Now, EndTime = Now.AddHours(8), CreatedAt = Now, CreatedBy = "x" };

	private void Returns()
		=> Api.Returns(nameof(IOpsRotaPlusApiClient.ListGroupsAsync),
			FakeApi.Items(new GroupResponse { Id = _peopleId, Name = "operators", Metadata = new JsonObject(), IsActive = true, CreatedAt = Now, UpdatedAt = Now }));

	private IRenderedComponent<PeoplePage> Open()
	{
		Grant(OpsRotaPlusApiPolicyNames.READ, OpsRotaPlusApiPolicyNames.MANAGE, OpsRotaPlusApiPolicyNames.ADMIN);
		Returns();
		return Render<PeoplePage>();
	}
}
