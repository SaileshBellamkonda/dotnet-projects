// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// Proves how the schedule of a group is cut into stretches. The expectations are the on-call rules: the highest priority
/// shift covering an instant is on call, an override takes the place of one person or of the whole group, and a person
/// who is switched off counts for nothing.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScheduleTests
{
	private const string READ = OpsRotaPlusApiPolicyNames.READ;

	private static readonly DateTime _day = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);

	private static readonly Guid _alice = Guid.Parse("00000000-0000-0000-0000-00000000000a");

	private static readonly Guid _bob = Guid.Parse("00000000-0000-0000-0000-00000000000b");

	private static readonly Guid _carol = Guid.Parse("00000000-0000-0000-0000-00000000000c");

	private readonly List<ShiftRoster> _shifts = [];

	private readonly List<OnCallOverride> _overrides = [];

	private readonly List<User> _users = [];

	[Fact]
	public async Task Schedule_AHigherPriorityShift_TakesOverOnlyWhileItCovers()
	{
		Shift(_alice, 0, 8, priority: 1);
		Shift(_bob, 2, 4, priority: 2);

		IReadOnlyList<ScheduleSegmentResponse> segments = await GetAsync(0, 8).ConfigureAwait(true);

		Assert.Equal([(_alice, 0, 2), (_bob, 2, 4), (_alice, 4, 8)], segments.Select(Span));
	}

	[Fact]
	public async Task Schedule_AnOverrideOfOnePerson_TakesTheirPlaceAndSaysWhose()
	{
		ShiftRoster shift = Shift(_alice, 0, 8);
		OnCallOverride handOver = Override(_alice, _carol, 1, 3);

		IReadOnlyList<ScheduleSegmentResponse> segments = await GetAsync(0, 8).ConfigureAwait(true);

		Assert.Equal([(_alice, 0, 1), (_carol, 1, 3), (_alice, 3, 8)], segments.Select(Span));
		Assert.Equal((handOver.Id, _alice, shift.Id), (segments[1].OverrideId!.Value, segments[1].ReplacedUserId!.Value, segments[1].ShiftId!.Value));
		Assert.Null(segments[0].OverrideId);
	}

	[Fact]
	public async Task Schedule_AnOverrideOfTheWholeGroup_IsAloneOnCall()
	{
		Shift(_alice, 0, 8);
		Shift(_bob, 0, 8);
		Override(replaced: null, _carol, 2, 4);

		IReadOnlyList<ScheduleSegmentResponse> segments = await GetAsync(0, 8).ConfigureAwait(true);

		Assert.Equal([(_alice, 0, 2), (_bob, 0, 2), (_carol, 2, 4), (_alice, 4, 8), (_bob, 4, 8)], segments.Select(Span));
		Assert.Equal((null, null), (segments[2].ShiftId, segments[2].Priority));
	}

	[Fact]
	public async Task Schedule_APersonSwitchedOff_CountsForNothing()
	{
		Shift(_alice, 0, 8, priority: 1);
		Shift(_bob, 0, 8, priority: 9);
		Override(_alice, _carol, 0, 8);
		SwitchOff(_bob);
		SwitchOff(_carol);

		IReadOnlyList<ScheduleSegmentResponse> segments = await GetAsync(0, 8).ConfigureAwait(true);

		Assert.Equal([(_alice, 0, 8)], segments.Select(Span));
	}

	// The same answer for a shift whatever period is asked for, so that a calendar keeps its entries.
	[Fact]
	public async Task Schedule_AStretchAcrossTheEdge_IsNotCut()
	{
		Shift(_alice, -10, 10, priority: 1);
		Shift(_bob, -8, -6, priority: 2);

		IReadOnlyList<ScheduleSegmentResponse> segments = await GetAsync(0, 4).ConfigureAwait(true);

		Assert.Equal([(_alice, -6, 10)], segments.Select(Span));
	}

	[Theory]
	[InlineData("?from=2026-03-01T00:00:00Z", HttpStatusCode.BadRequest)]
	[InlineData("?from=2026-03-01T00:00:00Z&to=2026-03-01T00:00:00Z", HttpStatusCode.BadRequest)]
	[InlineData("?from=2026-03-01T00:00:00Z&to=2027-03-03T00:00:00Z", HttpStatusCode.BadRequest)]
	[InlineData("?from=2026-03-01T00:00:00Z&to=2027-03-02T00:00:00Z", HttpStatusCode.OK)]
	public async Task Schedule_ThePeriod_IsBounded(string query, HttpStatusCode expected)
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client("alice", READ);

		using HttpResponseMessage response = await client.GetAsync(Route(query), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
	}

	[Fact]
	public async Task Schedule_OfAnUnknownGroup_IsNotFoundByTheRoute()
	{
		using ApiHost host = await StartAsync(groupExists: false).ConfigureAwait(true);
		using HttpClient client = host.Client("alice", READ);

		using HttpResponseMessage response = await client.GetAsync(Route("?from=2026-03-01T00:00:00Z&to=2026-03-02T00:00:00Z"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
	}

	private static (Guid, int, int) Span(ScheduleSegmentResponse segment)
		=> (segment.UserId, (int)(segment.StartTime - _day).TotalHours, (int)(segment.EndTime - _day).TotalHours);

	private static Uri Route(string query) => new($"/opsrotaplus/v1/assignment-groups/{Samples.Id}/schedule{query}", UriKind.Relative);

	private ShiftRoster Shift(Guid userId, int from, int to, int priority = 1)
	{
		ShiftRoster shift = Samples.Shift(userId, priority) with { Id = Guid.NewGuid(), StartTime = _day.AddHours(from), EndTime = _day.AddHours(to) };
		_shifts.Add(shift);
		return shift;
	}

	private OnCallOverride Override(Guid? replaced, Guid userId, int from, int to)
	{
		OnCallOverride handOver = Samples.Override(replaced, userId, Guid.NewGuid()) with { StartTime = _day.AddHours(from), EndTime = _day.AddHours(to) };
		_overrides.Add(handOver);
		return handOver;
	}

	private void SwitchOff(Guid userId)
		=> _users.Add(Samples.User(userId.ToString("N"), userId) with { IsActive = false });

	private async Task<IReadOnlyList<ScheduleSegmentResponse>> GetAsync(int from, int to)
	{
		using ApiHost host = await StartAsync().ConfigureAwait(false);
		using HttpClient client = host.Client("alice", READ);
		ListResponse<ScheduleSegmentResponse>? page = await client
			.GetFromJsonAsync<ListResponse<ScheduleSegmentResponse>>(
				Route($"?from={_day.AddHours(from):yyyy-MM-ddTHH:mm:ssZ}&to={_day.AddHours(to):yyyy-MM-ddTHH:mm:ssZ}"),
				TestContext.Current.CancellationToken)
			.ConfigureAwait(false);

		return page!.Items;
	}

	// The fakes answer like the stores: with whatever overlaps the period asked for.
	private Task<ApiHost> StartAsync(bool groupExists = true)
	{
		Fake<IOpsRotaPlusDataOperations> data = Fake<IOpsRotaPlusDataOperations>.New()
			.Returns(nameof(IOpsRotaPlusDataOperations.GetAssignmentGroupByIdAsync), groupExists ? Samples.AssignmentGroup() : null)
			.Returns(nameof(IOpsRotaPlusDataOperations.GetUsersByIdsAsync), _ => (IReadOnlyList<User>)_users)
			.Returns(nameof(IOpsRotaPlusDataOperations.GetShiftRostersByAssignmentGroupAsync),
				arguments => (IReadOnlyList<ShiftRoster>)[.. _shifts.Where(shift => shift.StartTime < (DateTime)arguments[2]! && shift.EndTime > (DateTime)arguments[1]!)]);
		Fake<IOpsRotaPlusOverrideStore> overrides = Fake<IOpsRotaPlusOverrideStore>.New()
			.Returns(nameof(IOpsRotaPlusOverrideStore.ListAsync),
				arguments => (IReadOnlyList<OnCallOverride>)[.. _overrides.Where(item => item.StartTime < (DateTime)arguments[1]! && item.EndTime > (DateTime)arguments[0]!)]);

		return ApiHost.StartAsync(configureBuilder: builder => builder.Services.AddSingleton(data.Instance).AddSingleton(overrides.Instance));
	}
}
