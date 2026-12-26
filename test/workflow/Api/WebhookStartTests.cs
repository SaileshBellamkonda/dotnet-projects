// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Serializing;

namespace GoldBull.Workflow.Api;

/// <summary>
/// One delivery starts one instance. A repeated delivery has no further effect unless every earlier attempt failed, and then
/// starts one new attempt up to <c>MaxStartAttempts</c>. The instance id is <c>webhook-{hook}-{key}-{n}</c>, the key being
/// SHA-256 over the hook and the signed content.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WebhookStartTests
{
	private const string BODY = """{"action":"opened","number":7}""";

	private static Dictionary<string, string?> GitHub(params (string Key, string Value)[] more)
	{
		Dictionary<string, string?> hooks = new() { ["ci:Scheme"] = "GitHub" };
		foreach ((string key, string value) in more)
		{
			hooks[key] = value;
		}

		return hooks;
	}

	[Fact]
	public async Task Delivery_StartsTheWorkflowWithTheEvent()
	{
		using WebhookTestHost host = new(GitHub(("ci:WorkflowVersion", "V2"), ("ci:AllowedHeaders:0", "X-GitHub-Delivery"), ("ci:AllowedHeaders:1", "X-Absent")));
		host.Time.Advance(TimeSpan.FromDays(10));

		using HttpResponseMessage response = await host.SendGitHubAsync("CI", BODY, headers: [("x-github-event", "pull_request"), ("x-github-delivery", "abc"), ("X-Other", "no")]);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		(string instanceId, string name, string? version, object? input, StartWorkflowOptions? options) = host.Client.LastStart!.Value;
		Assert.Matches("^webhook-ci-[0-9a-f]{64}-1$", instanceId);
		Assert.Equal(("Order", "V2"), (name, version));
		Assert.Null(options);

		JsonElement started = Json(input);
		Assert.Equal("ci", started.GetProperty("hook").GetString());
		Assert.Equal(instanceId.Split('-')[2], started.GetProperty("deliveryId").GetString());
		Assert.Equal("pull_request", started.GetProperty("eventType").GetString());
		Assert.Equal(DateTimeOffset.UnixEpoch.AddDays(10), started.GetProperty("receivedAt").GetDateTimeOffset());
		Assert.Equal(7, started.GetProperty("body").GetProperty("number").GetInt32());
		Assert.Equal("""{"X-GitHub-Delivery":"abc"}""", started.GetProperty("headers").GetRawText());
	}

	/// <summary>The stored input is history, so a token of the sender must never be part of it.</summary>
	[Fact]
	public async Task TokenDelivery_StoresNoToken()
	{
		using WebhookTestHost host = new(new Dictionary<string, string?> { ["alerts:Scheme"] = "Bearer" });

		using HttpResponseMessage response = await host.SendAsync(
			"alerts",
			new StringContent(BODY, Encoding.UTF8, "application/json"),
			headers: [("authorization", "Bearer " + WebhookTestHost.SECRET)]);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		string stored = ((PreSerializedPayload)host.Client.LastStart!.Value.Input!).Text!;
		Assert.DoesNotContain(WebhookTestHost.SECRET, stored, StringComparison.Ordinal);
		Assert.DoesNotContain("Bearer", stored, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public async Task Delivery_WithAFilterAndAProjection_StartsOnlyWhatMatches()
	{
		using WebhookTestHost host = new(GitHub(("ci:Filter", "body.action == 'opened'"), ("ci:Input", "{number: body.number, kind: eventType}")));

		using HttpResponseMessage skipped = await host.SendGitHubAsync("ci", """{"action":"closed"}""");
		using HttpResponseMessage started = await host.SendGitHubAsync("ci", BODY, headers: [("X-GitHub-Event", "issues")]);

		Assert.Equal(HttpStatusCode.OK, skipped.StatusCode);
		Assert.Null(skipped.Headers.Location);
		Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
		Assert.Equal(1, host.Starts);
		Assert.Equal("""{"number":7,"kind":"issues"}""", ((PreSerializedPayload)host.Client.LastStart!.Value.Input!).Text);
	}

	/// <summary>Every status but Failed makes a repeated delivery a duplicate, also Terminated and Canceled.</summary>
	/// <param name="status">The status of the first attempt.</param>
	[Theory]
	[InlineData(WorkflowStatus.Pending)]
	[InlineData(WorkflowStatus.Running)]
	[InlineData(WorkflowStatus.Suspended)]
	[InlineData(WorkflowStatus.Completed)]
	[InlineData(WorkflowStatus.Canceled)]
	[InlineData(WorkflowStatus.Terminated)]
	public async Task Redelivery_OfARetainedInstance_HasNoEffect(WorkflowStatus status)
	{
		using WebhookTestHost host = new(GitHub());
		using HttpResponseMessage first = await host.SendGitHubAsync("ci", BODY);
		string instanceId = host.Client.LastStart!.Value.InstanceId;
		host.Store.SnapshotsById = Snapshots((instanceId, status));

		using HttpResponseMessage again = await host.SendGitHubAsync("ci", BODY);

		Assert.Equal(HttpStatusCode.OK, again.StatusCode);
		Assert.Equal(1, host.Starts);
	}

	[Fact]
	public async Task Redelivery_AfterFailedAttempts_StartsTheNextUntilTheLimit()
	{
		using WebhookTestHost host = new(GitHub(("ci:MaxStartAttempts", "2")));
		using HttpResponseMessage first = await host.SendGitHubAsync("ci", BODY);
		string attempt1 = host.Client.LastStart!.Value.InstanceId;
		string attempt2 = attempt1[..^1] + "2";

		host.Store.SnapshotsById = Snapshots((attempt1, WorkflowStatus.Failed));
		using HttpResponseMessage second = await host.SendGitHubAsync("ci", BODY);
		Assert.Equal(HttpStatusCode.Accepted, second.StatusCode);
		Assert.Equal(attempt2, host.Client.LastStart!.Value.InstanceId);

		host.Store.SnapshotsById = Snapshots((attempt1, WorkflowStatus.Failed), (attempt2, WorkflowStatus.Failed));
		using HttpResponseMessage third = await host.SendGitHubAsync("ci", BODY);

		Assert.Equal(HttpStatusCode.UnprocessableEntity, third.StatusCode);
		Assert.Null(third.Headers.Location);
		Assert.Equal(2, host.Starts);
	}

	/// <summary>A purge removes the oldest attempt first; a later one that runs still counts.</summary>
	[Fact]
	public async Task Redelivery_WhenAnEarlyAttemptWasPurged_HasNoEffect()
	{
		using WebhookTestHost host = new(GitHub());
		using HttpResponseMessage first = await host.SendGitHubAsync("ci", BODY);
		string attempt2 = host.Client.LastStart!.Value.InstanceId[..^1] + "2";
		host.Store.SnapshotsById = Snapshots((attempt2, WorkflowStatus.Running));

		using HttpResponseMessage again = await host.SendGitHubAsync("ci", BODY);

		Assert.Equal(HttpStatusCode.OK, again.StatusCode);
		Assert.Equal(1, host.Starts);
	}

	/// <summary>Against a real store, so the race between the read and the create is decided by the store.</summary>
	[Fact]
	public async Task TwoDeliveriesAtOnce_StartOneInstance()
	{
		using WebhookTestHost host = new(GitHub(), services: static services =>
		{
			services.AddInMemoryWorkflowStore(static store => store.HubName = "default", "memory");
			services.AddKeyedSingleton("default", static (provider, _) => provider.GetRequiredKeyedService<IWorkflowStore>("memory"));
			services.AddKeyedSingleton<IWorkflowClient>("default", static (provider, _) => new WorkflowClient(provider.GetRequiredKeyedService<IWorkflowStore>("memory")));
		});

		HttpResponseMessage[] responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => host.SendGitHubAsync("ci", BODY)));

		Assert.Single(responses, static response => response.StatusCode == HttpStatusCode.Accepted);
		Assert.Equal(7, responses.Count(static response => response.StatusCode == HttpStatusCode.OK));
		Assert.Single(responses.Select(static response => response.Headers.Location).Distinct());
		foreach (HttpResponseMessage response in responses)
		{
			response.Dispose();
		}
	}

	/// <summary>With a window, the same content counts once per window: the receive time rounded down to the window is part of the key.</summary>
	[Fact]
	public async Task DeduplicationWindow_CountsTheSameContentAgainInALaterWindow()
	{
		using WebhookTestHost host = new(GitHub(("ci:DeduplicationWindow", "01:00:00")));

		using HttpResponseMessage first = await host.SendGitHubAsync("ci", BODY);
		string inFirstWindow = host.Client.LastStart!.Value.InstanceId;
		host.Time.Advance(TimeSpan.FromMinutes(59));
		using HttpResponseMessage second = await host.SendGitHubAsync("ci", BODY);
		Assert.Equal(inFirstWindow, host.Client.LastStart!.Value.InstanceId);

		// Across the edge of the window: two minutes after the second delivery, yet another delivery.
		host.Time.Advance(TimeSpan.FromMinutes(2));
		using HttpResponseMessage third = await host.SendGitHubAsync("ci", BODY);

		Assert.NotEqual(inFirstWindow, host.Client.LastStart!.Value.InstanceId);
	}

	/// <summary>A hook name with a full stop is a valid connection name, but an instance id takes no full stop.</summary>
	[Fact]
	public async Task HookNameWithAFullStop_GivesAValidInstanceId()
	{
		using WebhookTestHost host = new(new Dictionary<string, string?> { ["git.hub:Scheme"] = "GitHub" });

		using HttpResponseMessage response = await host.SendGitHubAsync("git.hub", BODY);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.True(InstanceIdRule.TryValidate(host.Client.LastStart!.Value.InstanceId, "id", out _));
	}

	private static Dictionary<string, WorkflowSnapshot> Snapshots(params (string InstanceId, WorkflowStatus Status)[] instances)
		=> instances.ToDictionary(static instance => instance.InstanceId, static instance => RunFixtures.Snapshot(instance.Status, instance.InstanceId), StringComparer.Ordinal);

	private static JsonElement Json(object? input) => JsonDocument.Parse(((PreSerializedPayload)input!).Text!).RootElement;
}
