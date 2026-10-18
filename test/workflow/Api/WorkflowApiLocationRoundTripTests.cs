// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Server.Kestrel.Core;

using Refit;

namespace GoldBull.Workflow.Api;

/// <summary>
/// The address the API reports for an instance or an entity, in a <c>Location</c> header, names that instance or entity
/// when a caller follows it.
/// </summary>
/// <remarks>
/// Runs on a real Kestrel socket: following an address whose id holds an encoded slash only reads back as the same id
/// where the server has the raw request target, which the in-memory test server never sets.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowApiLocationRoundTripTests
{
	// The characters that would end an unescaped address early or change what it says, in ids a store can hold.
	private static readonly string[] _names = ["a b", "a?b", "a#b"];

	// "a/b" and the literal "a%2Fb" are the pair that has to stay two names. No store holds either, so the control routes
	// answer 404 and report no address; an escaped address still has to read back as the same id.
	private static readonly string[] _unstorableNames = ["a/b", "a%2Fb", "orders/2026/7", "a%b", "a%41b"];

	// What the API accepts as an id to create or as an entity key, but an address still has to escape.
	private static readonly string[] _creatableNames = ["a:b", "a@b", "Заказ", "order:2026_07-1@x"];

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheLocationOfAnInstance_NamesThatInstance_WhenFollowed()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		IdRecordingWorkflowStore store = new();
		using KestrelApiFactory factory = new(store, new FakeWorkflowClient(), HttpProtocols.Http1);
		using HttpClient http = new() { BaseAddress = factory.Start() };
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);
		List<string> failures = [];

		foreach (string id in _names)
		{
			string expected = $"/v1/api/default/workflows/{Uri.EscapeDataString(id)}";

			using ApiResponse<string> terminated = await api.TerminateWorkflowAsync("default", id, new ControlRequest { Reason = "r" }, cancellationToken).ConfigureAwait(true);
			await CheckAsync(http, store, failures, $"terminate '{id}'", terminated.Headers?.Location, expected, "state", id, cancellationToken).ConfigureAwait(true);
		}

		foreach (string id in _unstorableNames)
		{
			string expected = $"/v1/api/default/workflows/{Uri.EscapeDataString(id)}";

			using ApiResponse<string> terminated = await api.TerminateWorkflowAsync("default", id, new ControlRequest { Reason = "r" }, cancellationToken).ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.NotFound, terminated.StatusCode);
			await CheckAsync(http, store, failures, $"read '{id}'", new Uri(expected, UriKind.Relative), expected, "state", id, cancellationToken).ConfigureAwait(true);
		}

		foreach (string id in _creatableNames)
		{
			string expected = $"/v1/api/default/workflows/{Uri.EscapeDataString(id)}";

			using ApiResponse<StartWorkflowResponse> started = await api.StartWorkflowAsync("default", new StartWorkflowRequest { Name = "Sample", InstanceId = id }, cancellationToken).ConfigureAwait(true);
			Assert.Equal(id, started.Content?.InstanceId);
			await CheckAsync(http, store, failures, $"start '{id}'", started.Headers?.Location, expected, "state", id, cancellationToken).ConfigureAwait(true);
		}

		Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
		Assert.NotEmpty(factory.Requests);
		Assert.All(factory.Requests, request => Assert.False(string.IsNullOrEmpty(request.RawTarget), "A request reached the server with no raw target."));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheLocationOfAnEntity_NamesThatEntity_WhenFollowed()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		IdRecordingWorkflowStore store = new();
		using KestrelApiFactory factory = new(store, new FakeWorkflowClient(), HttpProtocols.Http1);
		using HttpClient http = new() { BaseAddress = factory.Start() };
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);
		List<string> failures = [];

		foreach (string key in _creatableNames)
		{
			using ApiResponse<string> signaled = await api.SignalEntityAsync(
				"default",
				"counter",
				key,
				new SignalEntityRequest { Operation = "add", Input = JsonSerializer.SerializeToElement(1) },
				cancellationToken).ConfigureAwait(true);

			await CheckAsync(http, store, failures, $"signal '{key}'", signaled.Headers?.Location, $"/v1/api/default/entities/counter/{Uri.EscapeDataString(key)}", "entity", "@counter@" + key, cancellationToken).ConfigureAwait(true);
		}

		Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
		Assert.NotEmpty(factory.Requests);
		Assert.All(factory.Requests, request => Assert.False(string.IsNullOrEmpty(request.RawTarget), "A request reached the server with no raw target."));
	}

	private static async Task CheckAsync(
		HttpClient http,
		IdRecordingWorkflowStore store,
		List<string> failures,
		string operation,
		Uri? location,
		string expectedLocation,
		string kind,
		string expectedId,
		CancellationToken cancellationToken)
	{
		if (location is null || !string.Equals(location.OriginalString, expectedLocation, StringComparison.Ordinal))
		{
			failures.Add($"{operation}: expected the Location '{expectedLocation}', got '{location?.OriginalString ?? "<none>"}'");
			return;
		}

		store.Reset();
		using HttpResponseMessage followed = await http.GetAsync(location, cancellationToken).ConfigureAwait(true);

		if (store.Calls.Count == 0 || !store.Calls.Any(call => call.Kind == kind) || store.Calls.Any(call => !string.Equals(call.Id, expectedId, StringComparison.Ordinal)))
		{
			failures.Add($"{operation}: following '{location.OriginalString}' should read {kind} '{expectedId}', the store saw [{string.Join(", ", store.Calls.Select(call => $"{call.Kind} '{call.Id}'"))}]");
		}
	}
}
