// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;

using Microsoft.Extensions.Logging;

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// Proves the calendar feeds. A calendar program cannot sign in, so the address of a feed is its secret: the expectations
/// are that it is handed out once and only to somebody who may, that it works only while the people behind it are active,
/// and that it is written nowhere.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CalendarFeedTests : IDisposable
{
	private const string READ = OpsRotaPlusApiPolicyNames.READ;

	private const string MANAGE = READ + " " + OpsRotaPlusApiPolicyNames.MANAGE;

	private const string ROUTE = "/opsrotaplus/v1/calendar-feeds";

	// The last character of 32 bytes as base64url carries four bits only, so not every 43 characters are one.
	private static readonly string _token = new string('t', 42) + "A";

	private static readonly Guid _alice = Guid.Parse("00000000-0000-0000-0000-00000000000a");

	private static readonly Guid _bob = Guid.Parse("00000000-0000-0000-0000-00000000000b");

	private readonly Fake<IOpsRotaPlusCalendarFeedStore> _feeds = Fake<IOpsRotaPlusCalendarFeedStore>.New();

	private readonly Fake<IOpsRotaPlusDataOperations> _data = Fake<IOpsRotaPlusDataOperations>.New();

	private readonly CapturedLogs _logs = new();

	private readonly Dictionary<Guid, User> _users = new()
	{
		[_alice] = Samples.User("alice", _alice) with { FullName = "Alice Doe" },
		[_bob] = Samples.User("bob", _bob) with { FullName = "Bob Roe" },
	};

	private OpsRotaPlusApiOptions _options = new() { PublicBaseAddress = new Uri("https://rota.example.com/base/") };

	public CalendarFeedTests()
	{
		ShiftRoster[] shifts = [Samples.Shift(_alice), Samples.Shift(_bob) with { Id = Samples.OtherId }];
		_data
			.Returns(nameof(IOpsRotaPlusDataOperations.GetUserByExternalIdAsync), arguments => _users.Values.FirstOrDefault(user => user.UserId == (string)arguments[0]!))
			.Returns(nameof(IOpsRotaPlusDataOperations.GetUserByIdAsync), arguments => _users.GetValueOrDefault((Guid)arguments[0]!))
			.Returns(nameof(IOpsRotaPlusDataOperations.GetUsersByIdsAsync), _ => (IReadOnlyList<User>)[.. _users.Values])
			.Returns(nameof(IOpsRotaPlusDataOperations.GetAssignmentGroupByIdAsync), arguments => (Guid)arguments[0]! == Samples.Id ? Samples.AssignmentGroup() : null)
			.Returns(nameof(IOpsRotaPlusDataOperations.GetShiftRostersByAssignmentGroupAsync), _ => (IReadOnlyList<ShiftRoster>)shifts)
			.Returns(nameof(IOpsRotaPlusDataOperations.GetShiftRostersByUserAsync),
				arguments => (IReadOnlyList<ShiftRoster>)[.. shifts.Where(shift => shift.UserId == (Guid)arguments[0]!)]);
		_feeds.Returns(nameof(IOpsRotaPlusCalendarFeedStore.CreateAsync), Samples.Id);
	}

	[Fact]
	public async Task Create_OnesOwnFeed_HandsOutTheAddressAndStoresOnlyTheHashOfItsToken()
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);

		using HttpResponseMessage response = await CreateAsync(host, "alice", READ, "user", _alice).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.True(response.Headers.CacheControl?.NoStore);
		CreatedCalendarFeedResponse? created = await response.Content.ReadFromJsonAsync<CreatedCalendarFeedResponse>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(Samples.Id, created!.Id);
		string address = created.Address.AbsoluteUri;
		Assert.StartsWith("https://rota.example.com/base/opsrotaplus/v1/calendar/", address, StringComparison.Ordinal);
		string token = created.Address.Segments[^1][..^".ics".Length];
		Assert.Equal(43, token.Length);
		CalendarFeedCreateRequest stored = Assert.IsType<CalendarFeedCreateRequest>(Assert.Single(_feeds.Calls).Arguments[0]);
		Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes(token)), stored.TokenHash);
		Assert.Equal((CalendarFeedSubjectKind.User, _alice), (stored.SubjectKind, stored.SubjectId));
		Assert.DoesNotContain(_logs.Entries, entry => entry.Text.Contains(token, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("alice", READ, "user", "bob", HttpStatusCode.Forbidden)]
	[InlineData("alice", MANAGE, "user", "bob", HttpStatusCode.Created)]
	[InlineData("alice", READ, "group", "group", HttpStatusCode.Forbidden)]
	[InlineData("alice", MANAGE, "group", "group", HttpStatusCode.Created)]
	[InlineData("service", MANAGE, "group", "group", HttpStatusCode.Forbidden)]
	[InlineData("alice", MANAGE, "user", "nobody", HttpStatusCode.BadRequest)]
	[InlineData("alice", MANAGE, "group", "nobody", HttpStatusCode.BadRequest)]
	[InlineData("alice", MANAGE, "team", "group", HttpStatusCode.BadRequest)]
	public async Task Create_ForSomebodyElse_NeedsTheManagePolicy(string caller, string scopes, string kind, string subject, HttpStatusCode expected)
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		Guid subjectId = subject switch { "bob" => _bob, "group" => Samples.Id, _ => Guid.NewGuid() };

		using HttpResponseMessage response = await CreateAsync(host, caller, scopes, kind, subjectId).ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
		Assert.Equal(expected == HttpStatusCode.Created ? 1 : 0, _feeds.Calls.Count);
	}

	[Fact]
	public async Task Create_WithoutAPublicAddress_IsRefusedAndStoresNothing()
	{
		_options = new OpsRotaPlusApiOptions();
		using ApiHost host = await StartAsync().ConfigureAwait(true);

		using HttpResponseMessage response = await CreateAsync(host, "alice", READ, "user", _alice).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		Assert.Empty(_feeds.Calls);
	}

	[Theory]
	[InlineData("http://rota.example.com")]
	[InlineData("/rota")]
	public void AddOpsRotaPlusApi_AnAddressWithoutHttps_IsRefused(string address)
	{
		OpsRotaPlusApiOptions options = new() { PublicBaseAddress = new Uri(address, UriKind.RelativeOrAbsolute) };

		Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddOpsRotaPlusApi(options));
	}

	// A blank claim would name no caller, and a limit of none would refuse every request.
	[Theory]
	[InlineData(" ", 1, 1, 1, 1)]
	[InlineData("sub", 0, 1, 1, 1)]
	[InlineData("sub", 1, 0, 1, 1)]
	[InlineData("sub", 1, 1, 0, 1)]
	[InlineData("sub", 1, 1, 1, 0)]
	public void AddOpsRotaPlusApi_OptionsThatCannotWork_AreRefused(string claim, int acknowledgeAddress, int acknowledge, int calendarAddress, int calendar)
	{
		OpsRotaPlusApiOptions options = new()
		{
			UserClaimType = claim,
			AcknowledgeRequestsPerAddressPerMinute = acknowledgeAddress,
			AcknowledgeRequestsPerMinute = acknowledge,
			CalendarRequestsPerAddressPerMinute = calendarAddress,
			CalendarRequestsPerMinute = calendar,
		};

		Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddOpsRotaPlusApi(options));
	}

	[Theory]
	[InlineData(READ, "alice")]
	[InlineData(MANAGE, null)]
	public async Task List_ShowsOnesOwnFeeds_AndAllOfThemToAManager(string scopes, string? createdBy)
	{
		_feeds.Returns(nameof(IOpsRotaPlusCalendarFeedStore.ListAsync), new[] { Feed() });
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", scopes);

		ListResponse<CalendarFeedResponse>? page = await client
			.GetFromJsonAsync<ListResponse<CalendarFeedResponse>>(new Uri(ROUTE, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		CalendarFeedResponse feed = Assert.Single(page!.Items);
		Assert.Equal((Samples.Id, "user", _alice, "alice"), (feed.Id, feed.SubjectKind, feed.SubjectId, feed.CreatedBy));
		Assert.Equal(createdBy, Assert.Single(_feeds.Calls).Arguments[0]);
	}

	[Theory]
	[InlineData("alice", READ, true, true, HttpStatusCode.NoContent)]
	[InlineData("bob", READ, true, true, HttpStatusCode.Forbidden)]
	[InlineData("bob", MANAGE, true, true, HttpStatusCode.NoContent)]
	[InlineData("alice", READ, false, true, HttpStatusCode.NotFound)]
	[InlineData("alice", READ, true, false, HttpStatusCode.Conflict)]
	public async Task Revoke_IsForTheCreatorOrAManager(string caller, string scopes, bool known, bool revokable, HttpStatusCode expected)
	{
		_feeds.Returns(nameof(IOpsRotaPlusCalendarFeedStore.GetAsync), known ? Feed() : null);
		_feeds.Returns(nameof(IOpsRotaPlusCalendarFeedStore.RevokeAsync), revokable);
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client(caller, scopes);

		using HttpResponseMessage response = await client.DeleteAsync(new Uri($"{ROUTE}/{Samples.Id}", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
		Assert.Equal(expected is HttpStatusCode.NoContent or HttpStatusCode.Conflict, _feeds.Calls.Any(static call => call.Name == nameof(IOpsRotaPlusCalendarFeedStore.RevokeAsync)));
	}

	[Fact]
	public async Task Feed_OfAUser_HoldsTheirOwnShiftsAndNoContactDetail()
	{
		_feeds.Returns(nameof(IOpsRotaPlusCalendarFeedStore.FindByHashAsync), Feed());

		(HttpResponseMessage response, string calendar) = await FetchAsync(_token).ConfigureAwait(true);

		using (response)
		{
			Assert.Equal(HttpStatusCode.OK, response.StatusCode);
			Assert.Equal("text/calendar", response.Content.Headers.ContentType?.MediaType);
			Assert.Equal("no-cache, private", response.Headers.CacheControl?.ToString());
			Assert.Contains("SUMMARY:On call in network\r\n", calendar, StringComparison.Ordinal);
			Assert.Equal(1, Count(calendar, "BEGIN:VEVENT"));
			Assert.DoesNotContain("example.com", calendar, StringComparison.Ordinal);
			Assert.DoesNotContain("Bob", calendar, StringComparison.Ordinal);
			Assert.Equal(
				SHA256.HashData(Encoding.UTF8.GetBytes(_token)),
				((ReadOnlyMemory<byte>)_feeds.Calls[0].Arguments[0]!).ToArray());
		}
	}

	[Fact]
	public async Task Feed_OfAGroup_NamesEverybodyOnCall()
	{
		_feeds.Returns(nameof(IOpsRotaPlusCalendarFeedStore.FindByHashAsync), Feed(CalendarFeedSubjectKind.Group, Samples.Id));

		(HttpResponseMessage response, string calendar) = await FetchAsync(_token).ConfigureAwait(true);

		using (response)
		{
			Assert.Contains("SUMMARY:Alice Doe on call in network\r\n", calendar, StringComparison.Ordinal);
			Assert.Contains("SUMMARY:Bob Roe on call in network\r\n", calendar, StringComparison.Ordinal);
			Assert.DoesNotContain("example.com", calendar, StringComparison.Ordinal);
		}
	}

	[Fact]
	public async Task Feed_CoversThirtyDaysBackAndNinetyAhead()
	{
		_feeds.Returns(nameof(IOpsRotaPlusCalendarFeedStore.FindByHashAsync), Feed(CalendarFeedSubjectKind.Group, Samples.Id));

		(HttpResponseMessage response, _) = await FetchAsync(_token).ConfigureAwait(true);

		response.Dispose();
		FakeCall read = _data.Calls.First(static call => call.Name == nameof(IOpsRotaPlusDataOperations.GetShiftRostersByAssignmentGroupAsync));
		Assert.Equal((Samples.Time.AddDays(-30), Samples.Time.AddDays(90)), ((DateTime)read.Arguments[1]!, (DateTime)read.Arguments[2]!));
	}

	[Theory]
	[InlineData("unknown or revoked")]
	[InlineData("malformed")]
	[InlineData("subject switched off")]
	[InlineData("subject removed")]
	[InlineData("creator switched off")]
	[InlineData("group removed")]
	public async Task Feed_ThatNoLongerWorks_AnswersLikeOneThatNeverDid(string why)
	{
		CalendarFeed? feed = why switch
		{
			"unknown or revoked" => null,
			"subject removed" => Feed(subject: Guid.NewGuid()),
			"group removed" => Feed(CalendarFeedSubjectKind.Group, Guid.NewGuid()),
			"subject switched off" => Feed(subject: _bob),
			_ => Feed(),
		};

		if (why is "subject switched off")
		{
			_users[_bob] = _users[_bob] with { IsActive = false };
		}

		if (why is "creator switched off")
		{
			_users[_alice] = _users[_alice] with { IsActive = false };
		}

		_feeds.Returns(nameof(IOpsRotaPlusCalendarFeedStore.FindByHashAsync), feed);

		(HttpResponseMessage response, string body) = await FetchAsync(why == "malformed" ? "short" : _token).ConfigureAwait(true);

		using (response)
		{
			Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
			Assert.Equal("This calendar feed does not exist.", body);
		}
	}

	[Fact]
	public async Task Feed_WhenTheStoreFails_WritesTheTokenNowhere()
	{
		_feeds.Returns(nameof(IOpsRotaPlusCalendarFeedStore.FindByHashAsync), _ => throw new InvalidOperationException("the store is away"));

		(HttpResponseMessage response, string body) = await FetchAsync(_token).ConfigureAwait(true);

		using (response)
		{
			Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
			Assert.DoesNotContain("away", body, StringComparison.Ordinal);
			Assert.Contains(_logs.Entries, static entry => entry.Category.StartsWith("GoldBull", StringComparison.Ordinal) && entry.Level == LogLevel.Error);
			Assert.DoesNotContain(_logs.Entries, static entry => entry.Level >= LogLevel.Warning && entry.Text.Contains(_token, StringComparison.Ordinal));
			Assert.DoesNotContain(_logs.Entries, static entry => entry.Category.StartsWith("GoldBull", StringComparison.Ordinal) && entry.Text.Contains(_token, StringComparison.Ordinal));
		}
	}

	[Fact]
	public async Task Feed_AskedTooOften_IsLimited()
	{
		_options.CalendarRequestsPerAddressPerMinute = 1;
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client();

		using HttpResponseMessage first = await client.GetAsync(FeedAddress(_token), TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpResponseMessage second = await client.GetAsync(FeedAddress(_token), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.TooManyRequests), (first.StatusCode, second.StatusCode));
		Assert.NotNull(second.Headers.RetryAfter);
	}

	public void Dispose() => _logs.Dispose();

	private static Uri FeedAddress(string token) => new($"/opsrotaplus/v1/calendar/{token}.ics", UriKind.Relative);

	private static int Count(string text, string part) => text.Split(part).Length - 1;

	private static CalendarFeed Feed(CalendarFeedSubjectKind kind = CalendarFeedSubjectKind.User, Guid? subject = null)
		=> new()
		{
			Id = Samples.Id,
			SubjectKind = kind,
			SubjectId = subject ?? _alice,
			CreatedBy = "alice",
			CreatedAt = Samples.Time
		};

	private static async Task<HttpResponseMessage> CreateAsync(ApiHost host, string caller, string scopes, string kind, Guid subjectId)
	{
		using HttpClient client = host.Client(caller, scopes);

		return await client
			.PostAsJsonAsync(new Uri(ROUTE, UriKind.Relative), new CreateCalendarFeedRequest { SubjectKind = kind, SubjectId = subjectId }, TestContext.Current.CancellationToken)
			.ConfigureAwait(false);
	}

	private async Task<(HttpResponseMessage Response, string Body)> FetchAsync(string token)
	{
		using ApiHost host = await StartAsync().ConfigureAwait(false);
		using HttpClient client = host.Client();
		HttpResponseMessage response = await client.GetAsync(FeedAddress(token), TestContext.Current.CancellationToken).ConfigureAwait(false);

		return (response, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	private Task<ApiHost> StartAsync()
		=> ApiHost.StartAsync(_options, builder =>
		{
			builder.Logging.AddProvider(_logs);
			builder.Logging.SetMinimumLevel(LogLevel.Trace);
			builder.Services
				.AddSingleton<TimeProvider>(new FixedClock(new DateTimeOffset(Samples.Time)))
				.AddSingleton(_data.Instance)
				.AddSingleton(_feeds.Instance);
		});
}
