// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using Bunit.TestDoubles;

using Lumeo;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.OpsRotaPlus.Ui;

/// <summary>
/// The bUnit setup of the OpsRotaPlus screens: the module as a host registers it, a signed in user with the policies a
/// test grants, a clock the test moves and a fake of the API client.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "Base class of public test classes.")]
public abstract class OpsRotaPlusUiTestContext : BunitContext
{
	private protected static readonly Guid GroupId = Guid.Parse("11111111-2222-3333-4444-555555555555");

	private protected static readonly Guid AliceId = Guid.Parse("00000000-0000-0000-0000-00000000000a");

	private protected static readonly Guid BobId = Guid.Parse("00000000-0000-0000-0000-00000000000b");

	private protected static readonly DateTime Now = new(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc);

	/// <summary>Initializes the registrations every screen test needs.</summary>
	protected OpsRotaPlusUiTestContext()
	{
		Services.AddLumeo();
		JSInterop.Mode = JSRuntimeMode.Loose;
		Authorization = AddAuthorization();
		Authorization.SetAuthorized("alice");
		Grant(OpsRotaPlusApiPolicyNames.READ);
		Services.AddSingleton<TimeProvider>(Clock);
		Services.AddOpsRotaPlusUi(new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string?> { ["OpsRotaPlusApi:BaseAddress"] = "https://rota.example.com" })
			.Build());
		Services.AddSingleton(Api.Client);
		Api.Returns(nameof(IOpsRotaPlusApiClient.ListAssignmentGroupsAsync), FakeApi.Items(Group(GroupId, "network")))
			.Returns(nameof(IOpsRotaPlusApiClient.ListUsersAsync), FakeApi.Items(Person(AliceId, "Alice Doe"), Person(BobId, "Bob Roe")))
			.Returns(nameof(IOpsRotaPlusApiClient.GetMeAsync), FakeApi.Answer(new MeResponse { UserId = AliceId, Policies = [] }));
	}

	private protected FakeApi Api { get; } = FakeApi.Create();

	private protected ManualClock Clock { get; } = new(new DateTimeOffset(Now));

	private protected BunitAuthorizationContext Authorization { get; }

	private protected void Grant(params string[] policies) => Authorization.SetPolicies(policies);

	private protected static AssignmentGroupResponse Group(Guid id, string name, bool active = true)
		=> new() { Id = id, GroupId = name, GroupName = name, Metadata = new JsonObject(), IsActive = active, CreatedAt = Now, UpdatedAt = Now };

	private protected static UserResponse Person(Guid id, string name)
		=> new() { Id = id, UserId = name, FullName = name, Email = "person@example.com", Metadata = new JsonObject(), IsActive = true, CreatedAt = Now, UpdatedAt = Now };

	private protected static AlertResponse Alert(
		Guid id,
		string status = "Open",
		string severity = "High",
		JsonNode? data = null,
		DateTime? resolveBy = null,
		string? origin = null)
		=> new()
		{
			Id = id,
			AssignmentGroupId = GroupId,
			DedupKey = $"key-{id:N}",
			Status = status,
			RunNumber = 1,
			Severity = severity,
			Data = data ?? new JsonObject { ["labels"] = new JsonObject { ["alertname"] = "DiskFull" } },
			OpenedAt = Now,
			Deadline = new AlertDeadlineResponse { ResolveBy = resolveBy, Origin = origin, HeldSeconds = 0 }
		};
}
