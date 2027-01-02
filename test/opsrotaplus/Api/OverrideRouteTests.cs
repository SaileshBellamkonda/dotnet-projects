// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Json;

using GoldBull.OpsRotaPlus.Api.Client;

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// Who may add and cancel an override, which ones are refused and what the on-call and me routes answer. The
/// expectations are the access rules of the API: a caller with the respond right hands over only their own shifts, a
/// manager any and the whole group, and nothing is accepted that would page a person who cannot be reached.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OverrideRouteTests
{
	private const string READ = OpsRotaPlusApiPolicyNames.READ;

	private const string RESPOND = OpsRotaPlusApiPolicyNames.READ + " " + OpsRotaPlusApiPolicyNames.RESPOND;

	private const string MANAGE = RESPOND + " " + OpsRotaPlusApiPolicyNames.MANAGE;

	private const string ROUTE = "/opsrotaplus/v1/overrides";

	// The caller, the person taking over and somebody else.
	private static readonly Guid _alice = Samples.Id;

	private static readonly Guid _bob = Samples.OtherId;

	private static readonly Guid _carol = Guid.Parse("bbbbbbbb-7777-8888-9999-aaaaaaaaaaaa");

	private readonly Fake<IOpsRotaPlusDataOperations> _data = Fake<IOpsRotaPlusDataOperations>.New();

	private readonly Fake<IOpsRotaPlusOverrideStore> _overrides = Fake<IOpsRotaPlusOverrideStore>.New();

	private readonly Fake<IOpsRotaPlusContactResolver> _contacts = Fake<IOpsRotaPlusContactResolver>.New();

	private readonly RecordingNotifier _notifier = new();

	public OverrideRouteTests()
	{
		_data.Returns(nameof(IOpsRotaPlusDataOperations.GetUserByExternalIdAsync), arguments => (string)arguments[0]! == "alice" ? Samples.User("alice", _alice) : null);
		_data.Returns(nameof(IOpsRotaPlusDataOperations.GetUserByIdAsync), arguments => Samples.User("user", (Guid)arguments[0]!));
		_data.Returns(nameof(IOpsRotaPlusDataOperations.GetAssignmentGroupByIdAsync), Samples.AssignmentGroup());
		HasShift(Samples.Id, Now.AddHours(9));
		_contacts.Returns(nameof(IOpsRotaPlusContactResolver.ResolveUserAddressAsync), "someone@example.com");
		_overrides.Returns(nameof(IOpsRotaPlusOverrideStore.CreateAsync), Samples.Id);
		_overrides.Returns(nameof(IOpsRotaPlusOverrideStore.CancelAsync), true);
	}

	[Fact]
	public async Task Create_OfOnesOwnShiftWithRespond_AddsItAsTheCaller()
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);

		using HttpResponseMessage response = await CreateAsync(host, RESPOND, Request(_alice)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.Equal($"{ROUTE}/{Samples.Id}", response.Headers.Location!.OriginalString);
		FakeCall created = Created();
		OnCallOverrideCreateRequest sent = (OnCallOverrideCreateRequest)created.Arguments[0]!;
		Assert.Equal("alice", created.Actor);
		Assert.Equal(_alice, sent.ReplacedUserId);
		Assert.Equal(_bob, sent.UserId);
		Assert.Equal(DateTimeKind.Utc, sent.StartTime.Kind);
	}

	[Theory]
	[InlineData(RESPOND, false, HttpStatusCode.Forbidden)]
	[InlineData(RESPOND, true, HttpStatusCode.Forbidden)]
	[InlineData(MANAGE, false, HttpStatusCode.Created)]
	[InlineData(MANAGE, true, HttpStatusCode.Created)]
	public async Task Create_ForAnotherUserOrTheWholeGroup_NeedsManage(string scopes, bool wholeGroup, HttpStatusCode expected)
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);

		using HttpResponseMessage response = await CreateAsync(host, scopes, Request(wholeGroup ? null : _carol)).ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
		Assert.Equal(expected == HttpStatusCode.Created ? 1 : 0, _overrides.Calls.Count(static call => call.Name == nameof(IOpsRotaPlusOverrideStore.CreateAsync)));
	}

	[Fact]
	public async Task Create_ByACallerWhoIsNoUser_IsForbiddenWithRespond()
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("stranger", RESPOND);

		using HttpResponseMessage response = await client.PostAsJsonAsync(ROUTE, Request(_alice), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
	}

	// Naming oneself must not be enough: the override would keep the new person from handing over in that group and time.
	[Theory]
	[InlineData(false, 9, HttpStatusCode.Forbidden)]
	[InlineData(true, 8, HttpStatusCode.Forbidden)]
	[InlineData(true, 9, HttpStatusCode.Created)]
	public async Task Create_WithRespond_NeedsAShiftOfOnesOwnThatLastsToTheEnd(bool inTheGroup, int shiftEndsInHours, HttpStatusCode expected)
	{
		HasShift(inTheGroup ? Samples.Id : Samples.OtherId, Now.AddHours(shiftEndsInHours));
		using ApiHost host = await StartAsync().ConfigureAwait(true);

		using HttpResponseMessage response = await CreateAsync(host, RESPOND, Request(_alice)).ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
		Assert.Equal(expected == HttpStatusCode.Created ? 1 : 0, _overrides.Calls.Count(static call => call.Name == nameof(IOpsRotaPlusOverrideStore.CreateAsync)));
	}

	[Fact]
	public async Task Create_WithoutTheRespondRight_IsForbidden()
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);

		using HttpResponseMessage response = await CreateAsync(host, READ, Request(_alice)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		Assert.Empty(_overrides.Calls);
	}

	[Theory]
	[InlineData(OnCallOverrideConflict.Overlap)]
	[InlineData(OnCallOverrideConflict.Chain)]
	public async Task Create_ThatOverlapsOrChains_IsAConflict(OnCallOverrideConflict conflict)
	{
		_overrides.Returns(nameof(IOpsRotaPlusOverrideStore.CreateAsync), _ => throw new OnCallOverrideConflictException(conflict, "secret detail"));
		using ApiHost host = await StartAsync().ConfigureAwait(true);

		using HttpResponseMessage response = await CreateAsync(host, RESPOND, Request(_alice)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
		Assert.DoesNotContain("secret", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true), StringComparison.Ordinal);
	}

	[Fact]
	public async Task Create_ForAnInactiveNewPerson_IsRefused()
	{
		_data.Returns(nameof(IOpsRotaPlusDataOperations.GetUserByIdAsync), arguments => Samples.User("user", (Guid)arguments[0]!) with { IsActive = (Guid)arguments[0]! != _bob });

		await AssertRefusedAsync(Request(_alice), "userId").ConfigureAwait(true);
	}

	[Fact]
	public async Task Create_ForANewPersonWithoutAPersonalAddress_IsRefused()
	{
		// A chat address of their own is not enough: only e-mail, SMS and push reach the person.
		_contacts.Returns(nameof(IOpsRotaPlusContactResolver.ResolveUserAddressAsync),
			arguments => (NotificationType)arguments[1]! == NotificationType.Slack ? "C0000000000" : null);

		await AssertRefusedAsync(Request(_alice), "userId").ConfigureAwait(true);
	}

	[Fact]
	public async Task Create_ForANewPersonWithOnlyPush_IsAccepted()
	{
		_contacts.Returns(nameof(IOpsRotaPlusContactResolver.ResolveUserAddressAsync),
			arguments => (NotificationType)arguments[1]! == NotificationType.PushNotification ? "device" : null);
		using ApiHost host = await StartAsync().ConfigureAwait(true);

		using HttpResponseMessage response = await CreateAsync(host, RESPOND, Request(_alice)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
	}

	[Theory]
	[InlineData(-3, -1, "endTime")]
	[InlineData(1, 1, "endTime")]
	public async Task Create_WithAnEmptyOrPastRange_IsRefused(int startHours, int endHours, string member)
		=> await AssertRefusedAsync(Request(_alice) with { StartTime = Now.AddHours(startHours), EndTime = Now.AddHours(endHours) }, member).ConfigureAwait(true);

	[Fact]
	public async Task Create_WithOneselfAsTheNewPerson_IsRefused()
		=> await AssertRefusedAsync(Request(_alice) with { UserId = _alice }, "userId").ConfigureAwait(true);

	[Fact]
	public async Task Create_ForAnUnknownGroup_IsRefused()
	{
		_data.Returns(nameof(IOpsRotaPlusDataOperations.GetAssignmentGroupByIdAsync), (object?)null);

		await AssertRefusedAsync(Request(_alice), "assignmentGroupId").ConfigureAwait(true);
	}

	[Theory]
	[InlineData(RESPOND, "alice", HttpStatusCode.NoContent)]
	[InlineData(RESPOND, "carol", HttpStatusCode.Forbidden)]
	[InlineData(RESPOND, "nobody", HttpStatusCode.Forbidden)]
	[InlineData(MANAGE, "carol", HttpStatusCode.NoContent)]
	public async Task Cancel_IsForTheReplacedPersonOrAManager(string scopes, string replaced, HttpStatusCode expected)
	{
		Guid? replacedId = replaced switch { "alice" => _alice, "carol" => _carol, _ => null };
		_overrides.Returns(nameof(IOpsRotaPlusOverrideStore.GetAsync), Running(replacedId));
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", scopes);

		using HttpResponseMessage response = await client.DeleteAsync(new Uri($"{ROUTE}/{Samples.Id}", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
		Assert.Equal(expected == HttpStatusCode.NoContent ? 1 : 0, _overrides.Calls.Count(static call => call.Name == nameof(IOpsRotaPlusOverrideStore.CancelAsync) && call.Actor == "alice"));
	}

	[Theory]
	[InlineData(false, HttpStatusCode.NotFound)]
	[InlineData(true, HttpStatusCode.Conflict)]
	public async Task Cancel_OfAnUnknownOrCancelledOverride_Fails(bool exists, HttpStatusCode expected)
	{
		_overrides.Returns(nameof(IOpsRotaPlusOverrideStore.GetAsync), exists ? Running(_alice) with { CancelledAt = Samples.Time } : null);
		_overrides.Returns(nameof(IOpsRotaPlusOverrideStore.CancelAsync), false);
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", MANAGE);

		using HttpResponseMessage response = await client.DeleteAsync(new Uri($"{ROUTE}/{Samples.Id}", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
	}

	[Fact]
	public async Task List_PassesTheRangeAndAnswersWhatIsStored()
	{
		_overrides.Returns(nameof(IOpsRotaPlusOverrideStore.ListAsync), new[] { Samples.Override(_alice, _bob) });
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", READ);

		ListResponse<OverrideResponse>? listed = await client.GetFromJsonAsync<ListResponse<OverrideResponse>>(
			$"{ROUTE}?from=2026-03-01T00:00:00Z&to=2026-03-02T00:00:00Z&includeCancelled=true", TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpResponseMessage unbounded = await client.GetAsync(new Uri(ROUTE, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		OverrideResponse only = Assert.Single(listed!.Items);
		Assert.Equal(_alice, only.ReplacedUserId);
		Assert.Null(only.NotifiedAt);
		Assert.Equal(HttpStatusCode.BadRequest, unbounded.StatusCode);
		Assert.Equal(true, _overrides.Calls.Single().Arguments[3]);
	}

	[Theory]
	[InlineData("alice", RESPOND, true)]
	[InlineData("stranger", READ, false)]
	public async Task Me_AnswersTheUserAndTheGrantedPolicies(string caller, string scopes, bool known)
	{
		ArgumentNullException.ThrowIfNull(scopes);
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client(caller, scopes);

		MeResponse? me = await client.GetFromJsonAsync<MeResponse>("/opsrotaplus/v1/me", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(known ? _alice : null, me!.UserId);
		Assert.Equal(scopes.Split(' '), me.Policies);
	}

	[Fact]
	public async Task OnCall_NamesTheOverrideThatPutsSomeoneThere()
	{
		Guid overrideId = Guid.Parse("cccccccc-7777-8888-9999-aaaaaaaaaaaa");
		_data.Returns(nameof(IOpsRotaPlusDataOperations.GetShiftRostersByAssignmentGroupAsync), new[] { Samples.Shift(_alice) });
		_data.Returns(nameof(IOpsRotaPlusDataOperations.GetUsersByIdsAsync), new[] { Samples.User("alice", _alice), Samples.User("bob", _bob) });
		_overrides.Returns(nameof(IOpsRotaPlusOverrideStore.ListAsync), new[] { Samples.Override(_alice, _bob, overrideId) });
		_overrides.Returns(nameof(IOpsRotaPlusOverrideStore.GetOnCallAsync), new[] { _bob });
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", READ);

		ListResponse<OnCallResponse>? onCall = await client.GetFromJsonAsync<ListResponse<OnCallResponse>>(
			$"/opsrotaplus/v1/oncall?assignmentGroupId={Samples.Id}&at=2026-03-01T09:00:00Z", TestContext.Current.CancellationToken).ConfigureAwait(true);

		OnCallResponse entry = Assert.Single(onCall!.Items);
		Assert.Equal(_bob, entry.UserId);
		Assert.Equal(overrideId, entry.OverrideId);
		Assert.Equal(_alice, entry.ReplacedUserId);
		Assert.Null(entry.ShiftId);
	}

	[Fact]
	public async Task Create_TellsTheNewPerson()
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);

		using HttpResponseMessage response = await CreateAsync(host, RESPOND, Request(_alice)).ConfigureAwait(true);

		HandOverNotice notice = Assert.Single(_notifier.Notices);
		Assert.Equal(Samples.Id, notice.OverrideId);
		Assert.Equal([_bob], notice.RecipientIds);
		Assert.False(notice.Cancelled);
	}

	[Fact]
	public async Task Create_WhenTheNoticeCannotBeStarted_KeepsTheOverride()
	{
		_notifier.Failure = new InvalidOperationException("secret engine address");
		using ApiHost host = await StartAsync().ConfigureAwait(true);

		using HttpResponseMessage response = await CreateAsync(host, RESPOND, Request(_alice)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.DoesNotContain("secret", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true), StringComparison.Ordinal);
	}

	// The other party is told: whoever of the replaced and the new person did not cancel.
	[Theory]
	[InlineData("alice", "alice", "bob")]
	[InlineData("alice", "carol", "carol bob")]
	[InlineData("alice", "nobody", "bob")]
	public async Task Cancel_TellsTheOtherParty(string caller, string replaced, string told)
	{
		ArgumentNullException.ThrowIfNull(told);
		Guid? replacedId = replaced switch { "alice" => _alice, "carol" => _carol, _ => null };
		_overrides.Returns(nameof(IOpsRotaPlusOverrideStore.GetAsync), Running(replacedId));
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client(caller, MANAGE);

		using HttpResponseMessage response = await client.DeleteAsync(new Uri($"{ROUTE}/{Samples.Id}", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		HandOverNotice notice = Assert.Single(_notifier.Notices);
		Assert.True(notice.Cancelled);
		Assert.Equal(told.Split(' ').Select(static name => name == "bob" ? _bob : _carol), notice.RecipientIds);
	}

	// A period that is over cannot be handed back, and nobody is to be told about it.
	[Theory]
	[InlineData(0)]
	[InlineData(-48)]
	public async Task Cancel_OfAnOverrideThatHasEnded_IsRefused(int endedHoursFromNow)
	{
		_overrides.Returns(nameof(IOpsRotaPlusOverrideStore.GetAsync),
			Running(_alice) with { StartTime = Now.UtcDateTime.AddHours(-72), EndTime = Now.UtcDateTime.AddHours(endedHoursFromNow) });
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", RESPOND);

		using HttpResponseMessage response = await client.DeleteAsync(new Uri($"{ROUTE}/{Samples.Id}", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
		Assert.DoesNotContain(_overrides.Calls, static call => call.Name == nameof(IOpsRotaPlusOverrideStore.CancelAsync));
		Assert.Empty(_notifier.Notices);
	}

	[Fact]
	public async Task Map_WithoutANotifier_Fails()
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder();
		builder.Services.AddOpsRotaPlusApi();
		WebApplication app = builder.Build();
		await using (app.ConfigureAwait(true))
		{
			InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => app.MapOpsRotaPlusApi());

			Assert.Contains(nameof(IOpsRotaPlusHandOverNotifier), exception.Message, StringComparison.Ordinal);
		}
	}

	private static DateTimeOffset Now => new(DateTime.UtcNow.Date.AddHours(12), TimeSpan.Zero);

	// An override of Bob that is in force at the time of the test clock.
	private static OnCallOverride Running(Guid? replaced)
		=> Samples.Override(replaced, _bob) with { StartTime = Now.UtcDateTime.AddHours(-1), EndTime = Now.UtcDateTime.AddHours(8) };

	// The clock of the host is fixed at Now, so a range is in the past or not whenever the test runs.
	private Task<ApiHost> StartAsync()
		=> ApiHost.StartAsync(configureBuilder: builder => builder.Services
			.AddSingleton<TimeProvider>(new FixedClock(Now))
			.AddSingleton(_data.Instance)
			.AddSingleton(_overrides.Instance)
			.AddSingleton(_contacts.Instance)
			.AddSingleton<IOpsRotaPlusHandOverNotifier>(_notifier));

	// What the store answers for the shifts of the caller.
	private void HasShift(Guid assignmentGroupId, DateTimeOffset end) =>
		_data.Returns(
			nameof(IOpsRotaPlusDataOperations.GetShiftRostersByUserAsync),
			(IReadOnlyList<ShiftRoster>)
			[
				Samples.Shift(_alice) with { AssignmentGroupId = assignmentGroupId, StartTime = Now.UtcDateTime, EndTime = end.UtcDateTime },
			]);

	private static CreateOverrideRequest Request(Guid? replaced) => new()
	{
		AssignmentGroupId = Samples.Id,
		ReplacedUserId = replaced,
		UserId = _bob,
		StartTime = Now.AddHours(1).ToOffset(TimeSpan.FromHours(2)),
		EndTime = Now.AddHours(9),
	};

	private static async Task<HttpResponseMessage> CreateAsync(ApiHost host, string scopes, CreateOverrideRequest request)
	{
		using HttpClient client = host.Client("alice", scopes);

		return await client.PostAsJsonAsync(ROUTE, request, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private async Task AssertRefusedAsync(CreateOverrideRequest request, string member)
	{
		using ApiHost host = await StartAsync().ConfigureAwait(false);

		using HttpResponseMessage response = await CreateAsync(host, MANAGE, request).ConfigureAwait(false);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Contains($"\"{member}\"", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(false), StringComparison.Ordinal);
		Assert.DoesNotContain(_overrides.Calls, static call => call.Name == nameof(IOpsRotaPlusOverrideStore.CreateAsync));
	}

	private FakeCall Created() => _overrides.Calls.Single(static call => call.Name == nameof(IOpsRotaPlusOverrideStore.CreateAsync));
}
