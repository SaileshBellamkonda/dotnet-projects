// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Api.Client;

using Refit;

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// The client against the API on a test server: what it puts into the query and the body arrives, and the answers read
/// back.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ClientRoundTripTests
{
	private const string ALL_SCOPES = "opsrotaplus.read opsrotaplus.respond opsrotaplus.manage opsrotaplus.admin";

	private readonly Fake<IOpsRotaPlusDataOperations> _data = Fake<IOpsRotaPlusDataOperations>.New();

	private readonly Fake<IOpsRotaPlusAlertQueries> _queries = Fake<IOpsRotaPlusAlertQueries>.New();

	[Fact]
	public async Task TheAlertFilters_ArriveAsSent()
	{
		_queries.Returns(nameof(IOpsRotaPlusAlertQueries.ListAsync), new AlertPage { Alerts = [] });
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient http = host.Client("alice", ALL_SCOPES);
		IOpsRotaPlusApiClient client = OpsRotaPlusApiClientFactory.Create(http);
		DateTimeOffset from = new(2026, 3, 1, 10, 0, 0, TimeSpan.FromHours(2));

		using ApiResponse<AlertPageResponse> page = await client.ListAlertsAsync(
			status: ["Open", "Acknowledged"],
			severity: ["High"],
			assigneeUserId: Samples.OtherId,
			openedFrom: from,
			pageSize: 7,
			continuationToken: "a+b/c=",
			cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, page.StatusCode);
		AlertQuery query = Assert.IsType<AlertQuery>(_queries.Calls[0].Arguments[0]);
		Assert.Equal([AlertStatus.Open, AlertStatus.Acknowledged], query.Statuses);
		Assert.Equal(from.UtcDateTime, query.OpenedFrom);
		Assert.Equal((Samples.OtherId, 7, "a+b/c="), (query.AssigneeUserId, query.PageSize, query.ContinuationToken));
	}

	[Fact]
	public async Task TheShiftWindowAndTheInstantOfOnCall_ArriveAsSent()
	{
		_data.Returns(nameof(IOpsRotaPlusDataOperations.GetActiveAssignmentGroupsAsync), new[] { Samples.AssignmentGroup() });
		Fake<IOpsRotaPlusOverrideStore> overrides = Fake<IOpsRotaPlusOverrideStore>.New();
		using ApiHost host = await ApiHost.StartAsync(configureBuilder: builder => builder.Services
			.AddSingleton(_data.Instance)
			.AddSingleton(overrides.Instance)).ConfigureAwait(true);
		using HttpClient http = host.Client("alice", ALL_SCOPES);
		IOpsRotaPlusApiClient client = OpsRotaPlusApiClientFactory.Create(http);
		DateTimeOffset from = new(2026, 3, 1, 10, 0, 0, TimeSpan.FromHours(2));

		using ApiResponse<ListResponse<ShiftResponse>> shifts = await client
			.ListShiftsAsync(userId: Samples.Id, from: from, until: from.AddDays(1), cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);
		using ApiResponse<ListResponse<OnCallResponse>> onCall = await client
			.ListOnCallAsync(at: from, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (shifts.StatusCode, onCall.StatusCode));
		Assert.Equal(from.UtcDateTime, _data.Calls[0].Arguments[1]);
		Assert.Equal(from.UtcDateTime, Assert.Single(overrides.Calls).Arguments[1]);
	}

	[Fact]
	public async Task ACreateAndAChange_ArriveAsSent()
	{
		_data.Returns(nameof(IOpsRotaPlusDataOperations.CreateGroupAsync), Samples.Id);
		_data.Returns(nameof(IOpsRotaPlusDataOperations.UpdateGroupAsync), value: true);
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient http = host.Client("alice", ALL_SCOPES);
		IOpsRotaPlusApiClient client = OpsRotaPlusApiClientFactory.Create(http);

		using ApiResponse<CreatedResponse> created = await client
			.CreateGroupAsync(new CreateGroupRequest { Name = "ops", Metadata = new JsonObject { ["team"] = 1 } }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		using IApiResponse changed = await client
			.UpdateGroupAsync(Samples.Id, new UpdateGroupRequest { ClearDescription = true }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal((HttpStatusCode.Created, Samples.Id), (created.StatusCode, created.Content!.Id));
		Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
		Assert.Equal("""{"team":1}""", Assert.IsType<GroupCreateRequest>(_data.Calls[0].Arguments[0]).Metadata.ToJsonString());
		GroupUpdateRequest update = Assert.IsType<GroupUpdateRequest>(_data.Calls[1].Arguments[0]);
		Assert.True(update.ClearDescription);
		Assert.Null(update.Name);
	}

	[Fact]
	public void TheRegisteredClient_UsesTheGivenAddress()
	{
		ServiceCollection services = new();
		services.AddOpsRotaPlusApiClient(new Uri("https://rota.example.com"));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.NotNull(provider.GetRequiredService<IOpsRotaPlusApiClient>());
		Assert.Throws<ArgumentNullException>(() => services.AddOpsRotaPlusApiClient(null!));
	}

	private Task<ApiHost> StartAsync()
		=> ApiHost.StartAsync(configureBuilder: builder => builder.Services.AddSingleton(_data.Instance).AddSingleton(_queries.Instance));
}
