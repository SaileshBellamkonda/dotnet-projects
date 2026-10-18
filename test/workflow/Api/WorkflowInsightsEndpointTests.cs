// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Contracts;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the trend, the entity total, and paged, summarised and single-event history reads, with a store that has the
/// insights facet and with one that does not.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowInsightsEndpointTests
{
	private const string HISTORY_ROUTE = "/v1/api/default/workflows/i/executions/e/history";

	/// <summary>A store with durable entities but no insights facet.</summary>
	private interface IEntityOnlyStore : IWorkflowStore, IWorkflowEntityStore
	{
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Trend_ReturnsEveryBucketOfTheRange_IncludingTheEmptyOnes()
	{
		DateTime start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
		FakeWorkflowStore store = new()
		{
			Trend =
			[
				new WorkflowTrendBucket
				{
					Start = start.AddHours(1),
					Created = 2,
					CompletedByStatus = new Dictionary<WorkflowStatus, long> { [WorkflowStatus.Failed] = 1 },
				},
			],
		};

		// Two and a half intervals: the last one is shorter, and still its own bucket.
		using HttpResponseMessage response = await GetAsync(
			store,
			"/v1/api/default/workflows/counts/trend?from=2026-01-01T00:00:00Z&to=2026-01-01T02:30:00Z&bucket=01:00:00&namePrefix=Order&tag=team:payments").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		using JsonDocument document = await ReadJsonAsync(response).ConfigureAwait(true);
		JsonElement buckets = document.RootElement.GetProperty("buckets");
		Assert.Equal(3, buckets.GetArrayLength());
		Assert.Equal([0L, 2L, 0L], buckets.EnumerateArray().Select(bucket => bucket.GetProperty("created").GetInt64()));
		Assert.Equal(
			[start, start.AddHours(1), start.AddHours(2)],
			buckets.EnumerateArray().Select(bucket => bucket.GetProperty("start").GetDateTime().ToUniversalTime()));
		Assert.Equal(1, buckets[1].GetProperty("completedByStatus").GetProperty("Failed").GetInt64());

		Assert.Equal(start, store.LastTrendQuery!.TimeFrom);
		Assert.Equal(start.AddMinutes(150), store.LastTrendQuery.TimeTo);
		Assert.Equal(TimeSpan.FromHours(1), store.LastTrendQuery.Bucket);
		Assert.Equal("Order", store.LastTrendQuery.NamePrefix);
		Assert.Equal(new Dictionary<string, string>(StringComparer.Ordinal) { ["team"] = "payments" }, store.LastTrendQuery.Tags);
	}

	[Theory]
	[InlineData("", false)]
	[InlineData("&includeHidden=false", false)]
	[InlineData("&includeHidden=true", true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Trend_LeavesHiddenInstancesOutUnlessAskedFor(string parameter, bool included)
	{
		FakeWorkflowStore store = new();

		using HttpResponseMessage response = await GetAsync(
			store,
			$"/v1/api/default/workflows/counts/trend?from=2026-01-01T00:00:00Z&to=2026-01-01T01:00:00Z&bucket=01:00:00{parameter}").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(included, store.LastTrendQuery!.IncludeHidden);
	}

	[Theory]
	[InlineData("from=2026-01-01T00:00:00Z&to=2026-01-01T00:00:00Z&bucket=01:00:00")]
	[InlineData("from=2026-01-01T00:00:00Z&to=2026-01-02T00:00:00Z&bucket=00:00:00")]
	[InlineData("from=2026-01-01T00:00:00Z&to=2026-01-02T00:00:00Z&bucket=00:00:00.5000000")]
	[InlineData("from=2026-01-01T00:00:00Z&to=2026-01-01T00:08:21Z&bucket=00:00:01")]
	[InlineData("from=2026-01-01T00:00:00Z&to=2026-01-02T00:00:00Z")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Trend_AnInvalidRangeOrBucket_Is400_AndNeverReachesTheStore(string query)
	{
		FakeWorkflowStore store = new();

		using HttpResponseMessage response = await GetAsync(store, $"/v1/api/default/workflows/counts/trend?{query}").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastTrendQuery);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Trend_FiveHundredBuckets_IsAllowed()
	{
		// The vacuity guard for the cap above, which rejects 501.
		using HttpResponseMessage response = await GetAsync(
			new FakeWorkflowStore(),
			"/v1/api/default/workflows/counts/trend?from=2026-01-01T00:00:00Z&to=2026-01-01T00:08:20Z&bucket=00:00:01").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		using JsonDocument document = await ReadJsonAsync(response).ConfigureAwait(true);
		Assert.Equal(500, document.RootElement.GetProperty("buckets").GetArrayLength());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Trend_AStoreWithoutTheFacet_Is501()
	{
		using HttpResponseMessage response = await GetAsync(
			WithoutInsights(new FakeWorkflowStore()),
			"/v1/api/default/workflows/counts/trend?from=2026-01-01T00:00:00Z&to=2026-01-02T00:00:00Z&bucket=01:00:00").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListEntities_IncludeTotal_EmitsTheHeaderForTheSameFilter()
	{
		FakeWorkflowStore store = new() { EntityCount = 41 };

		using HttpResponseMessage response = await GetAsync(store, "/v1/api/default/entities?includeTotal=true&instanceIdStartsWith=%40counter%40&lockedOnly=true").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal("41", Assert.Single(response.Headers.GetValues("X-Total-Count")));
		Assert.Equal("@counter@", store.LastEntityCountQuery!.InstanceIdStartsWith);
		Assert.True(store.LastEntityCountQuery.LockedOnly);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListEntities_WithoutIncludeTotal_DoesNotPayForTheCount()
	{
		FakeWorkflowStore store = new();

		using HttpResponseMessage response = await GetAsync(store, "/v1/api/default/entities").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.False(response.Headers.Contains("X-Total-Count"));
		Assert.Null(store.LastEntityCountQuery);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListEntities_IncludeTotal_OnAStoreWithoutTheFacet_Is501_ButThePlainListStillWorks()
	{
		IWorkflowStore store = WithoutInsights(new FakeWorkflowStore());

		using HttpResponseMessage total = await GetAsync(store, "/v1/api/default/entities?includeTotal=true").ConfigureAwait(true);
		using HttpResponseMessage plain = await GetAsync(store, "/v1/api/default/entities").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, total.StatusCode);
		Assert.Equal(HttpStatusCode.OK, plain.StatusCode);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task History_PagesConcatenateToTheWholeHistory(bool withFacet)
	{
		FakeWorkflowStore fake = new() { History = [.. Enumerable.Range(0, 5).Select(sequence => Envelope(sequence, """{"eventType":"TurnStarted","eventId":-1}"""))] };
		IWorkflowStore store = withFacet ? fake : WithoutInsights(fake);

		List<long> collected = [];
		List<string> cursors = [];
		string query = "?pageSize=2";
		while (true)
		{
			using HttpResponseMessage response = await GetAsync(store, HISTORY_ROUTE + query).ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.OK, response.StatusCode);
			using JsonDocument document = await ReadJsonAsync(response).ConfigureAwait(true);
			collected.AddRange(document.RootElement.EnumerateArray().Select(entry => entry.GetProperty("sequenceNumber").GetInt64()));

			if (!response.Headers.TryGetValues("X-Next-Sequence", out IEnumerable<string>? next))
			{
				break;
			}

			cursors.Add(Assert.Single(next));
			query = $"?pageSize=2&afterSequence={cursors[^1]}";
		}

		Assert.Equal([0L, 1L, 2L, 3L, 4L], collected);
		Assert.Equal(["1", "3"], cursors);
		Assert.Equal(withFacet ? 3 : 0, fake.HistoryPageReads);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task History_WithoutPagingParameters_ReturnsEverythingThroughTheReplayRead()
	{
		FakeWorkflowStore store = new() { History = [.. Enumerable.Range(0, 3).Select(sequence => Envelope(sequence, """{"eventType":"TurnStarted"}"""))] };

		using HttpResponseMessage response = await GetAsync(store, HISTORY_ROUTE).ConfigureAwait(true);

		using JsonDocument document = await ReadJsonAsync(response).ConfigureAwait(true);
		Assert.Equal(3, document.RootElement.GetArrayLength());
		Assert.False(response.Headers.Contains("X-Next-Sequence"));
		Assert.Equal(0, store.HistoryPageReads);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task History_Summary_ReplacesALargePayloadWithAPreviewAndItsSize()
	{
		string input = new('é', 5000);
		string stackTrace = new('s', 5000);
		FakeWorkflowStore store = new()
		{
			History =
			[
				Envelope(0, JsonSerializer.Serialize(new { eventType = "StepScheduled", eventId = 4, name = "Charge", input })),
				Envelope(1, JsonSerializer.Serialize(new
				{
					eventType = "StepFailed",
					eventId = -1,
					taskScheduledId = 4,
					failureDetails = new { errorType = "System.TimeoutException", stackTrace },
				})),
			],
		};

		using HttpResponseMessage response = await GetAsync(store, HISTORY_ROUTE + "?summary=true").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Neither long string is sent whole. The accented input alone would be 30,000 characters once escaped.
		Assert.True(body.Length < 4000, $"The summary is {body.Length} characters long.");

		using JsonDocument document = JsonDocument.Parse(body);
		JsonElement scheduled = document.RootElement[0];
		Assert.Equal(input[..256], scheduled.GetProperty("payloadPreview").GetString());
		Assert.Equal(10000, scheduled.GetProperty("payloadSize").GetInt64());
		Assert.False(scheduled.GetProperty("raw").TryGetProperty("input", out _));
		Assert.Equal("Charge", scheduled.GetProperty("raw").GetProperty("name").GetString());

		JsonElement failed = document.RootElement[1];
		Assert.False(failed.TryGetProperty("payloadPreview", out _));
		Assert.Equal(4, failed.GetProperty("raw").GetProperty("taskScheduledId").GetInt32());
		JsonElement failure = failed.GetProperty("raw").GetProperty("failureDetails");
		Assert.Equal("System.TimeoutException", failure.GetProperty("errorType").GetString());
		Assert.Equal(stackTrace[..256], failure.GetProperty("stackTrace").GetString());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task History_Summary_BoundsContainersAndMemberNames_AndMarksEachCut()
	{
		string longName = new('n', 5000);
		Dictionary<string, int> properties = Enumerable.Range(0, 10_000).ToDictionary(index => string.Create(CultureInfo.InvariantCulture, $"p{index}"));
		Dictionary<string, int> named = new() { [longName + "a"] = 1, [longName + "b"] = 2 };
		FakeWorkflowStore store = new()
		{
			History =
			[
				Envelope(0, JsonSerializer.Serialize(new
				{
					eventType = "StepFailed",
					eventId = -1,
					failureDetails = new { properties, items = Enumerable.Range(0, 10_000), named },
				})),
			],
		};

		using HttpResponseMessage response = await GetAsync(store, HISTORY_ROUTE + "?summary=true").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.True(body.Length < 5000, $"The summary is {body.Length} characters long.");

		using JsonDocument document = JsonDocument.Parse(body);
		JsonElement failure = document.RootElement[0].GetProperty("raw").GetProperty("failureDetails");

		JsonElement cutObject = failure.GetProperty("properties");
		Assert.Equal(101, cutObject.EnumerateObject().Count());
		Assert.Equal(99, cutObject.GetProperty("p99").GetInt32());
		Assert.False(cutObject.TryGetProperty("p100", out _));
		Assert.Equal(9900, cutObject.GetProperty("$omitted").GetInt32());

		JsonElement cutArray = failure.GetProperty("items");
		Assert.Equal(101, cutArray.GetArrayLength());
		Assert.Equal(99, cutArray[99].GetInt32());
		Assert.Equal(9900, cutArray[100].GetProperty("$omitted").GetInt32());

		// Both names are cut to the same start, so the position keeps them apart.
		string start = new string('n', 256) + "…";
		string[] expectedNames = [start + "0", start + "1"];
		string[] names = [.. failure.GetProperty("named").EnumerateObject().Select(member => member.Name)];
		Assert.Equal(expectedNames, names);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task History_Summary_DoesNotSplitASurrogatePair()
	{
		string result = new string('a', 255) + "\U0001F600" + "tail";
		FakeWorkflowStore store = new()
		{
			History = [Envelope(0, JsonSerializer.Serialize(new { eventType = "StepCompleted", eventId = -1, taskScheduledId = 0, result }))],
		};

		using HttpResponseMessage response = await GetAsync(store, HISTORY_ROUTE + "?summary=true").ConfigureAwait(true);

		using JsonDocument document = await ReadJsonAsync(response).ConfigureAwait(true);
		Assert.Equal(new string('a', 255), document.RootElement[0].GetProperty("payloadPreview").GetString());
		Assert.Equal(Encoding.UTF8.GetByteCount(result), document.RootElement[0].GetProperty("payloadSize").GetInt64());
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task HistoryEvent_ReturnsTheWholePayload_AndIs404ForAnUnknownSequence(bool withFacet)
	{
		string input = new('x', 5000);
		FakeWorkflowStore fake = new()
		{
			History =
			[
				Envelope(0, """{"eventType":"TurnStarted"}"""),
				Envelope(1, JsonSerializer.Serialize(new { eventType = "StepScheduled", eventId = 0, name = "Charge", input })),
			],
		};
		IWorkflowStore store = withFacet ? fake : WithoutInsights(fake);

		using HttpResponseMessage found = await GetAsync(store, HISTORY_ROUTE + "/1").ConfigureAwait(true);
		using HttpResponseMessage first = await GetAsync(store, HISTORY_ROUTE + "/0").ConfigureAwait(true);
		using HttpResponseMessage unknown = await GetAsync(store, HISTORY_ROUTE + "/2").ConfigureAwait(true);
		using HttpResponseMessage negative = await GetAsync(store, HISTORY_ROUTE + "/-1").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, found.StatusCode);
		using JsonDocument document = await ReadJsonAsync(found).ConfigureAwait(true);
		Assert.Equal(1, document.RootElement.GetProperty("sequenceNumber").GetInt64());
		Assert.Equal(input, document.RootElement.GetProperty("raw").GetProperty("input").GetString());
		Assert.False(document.RootElement.TryGetProperty("payloadPreview", out _));
		Assert.Equal(HttpStatusCode.OK, first.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, negative.StatusCode);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Entrypoint_ReportsTheInsightFeaturesOnlyForAStoreThatHasThem(bool withFacet)
	{
		FakeWorkflowStore fake = new();

		using HttpResponseMessage response = await GetAsync(withFacet ? fake : WithoutInsights(fake), "/v1/api/default").ConfigureAwait(true);

		using JsonDocument document = await ReadJsonAsync(response).ConfigureAwait(true);
		JsonElement features = document.RootElement.GetProperty("features");
		Assert.Equal(withFacet, features.GetProperty(WorkflowApiFeatures.WORKFLOW_TREND).GetBoolean());
		Assert.Equal(withFacet, features.GetProperty(WorkflowApiFeatures.ENTITY_COUNT).GetBoolean());
		Assert.True(features.GetProperty(WorkflowApiFeatures.WORKFLOW_HISTORY_SUMMARY).GetBoolean());
	}

	/// <summary>Wraps a fake so it offers the store and entity facets but not insights.</summary>
	private static IWorkflowStore WithoutInsights(FakeWorkflowStore store)
	{
		IEntityOnlyStore proxy = DispatchProxy.Create<IEntityOnlyStore, ForwardingProxy>();
		((ForwardingProxy)(object)proxy).Target = store;
		return proxy;
	}

	private static async Task<HttpResponseMessage> GetAsync(IWorkflowStore store, string path)
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
			services => services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => store)));
		using HttpClient client = host.CreateClient();

		return await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
		=> JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));

	private static WorkflowHistoryEnvelope Envelope(long sequence, string payload)
		=> new() { SequenceNumber = sequence, Payload = payload };

	/// <summary>Forwards every call to <see cref="Target"/>, which hides whatever else that object implements.</summary>
	[SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "A proxy type must not be sealed: the proxy that DispatchProxy generates derives from it.")]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "DispatchProxy creates it.")]
	private class ForwardingProxy : DispatchProxy
	{
		public object? Target { get; set; }

		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
		{
			ArgumentNullException.ThrowIfNull(targetMethod);
			return targetMethod.Invoke(Target, args);
		}
	}
}
