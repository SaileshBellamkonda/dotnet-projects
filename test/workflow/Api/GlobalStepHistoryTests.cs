// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Mvc.Testing;

using Refit;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves that no history read of the management plane returns a global step result, while the store route a worker
/// replays from returns the stored text.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GlobalStepHistoryTests
{
	private const string VALUE = "global-result-value";
	private const string HISTORY = "/v1/api/default/workflows/i/executions/e/history";

	private const string TURN = """{"eventType":"TurnStarted","globalResults":[{"taskId":0,"step":"$global/Hash","name":"n","result":"global-result-value"}],"eventId":-1,"isPlayed":false,"timestamp":"2026-01-02T03:04:05Z"}""";

	[Theory]
	[InlineData(HISTORY)]
	[InlineData(HISTORY + "?pageSize=1")]
	[InlineData(HISTORY + "?summary=true")]
	[InlineData(HISTORY + "?summary=true&pageSize=1")]
	[InlineData(HISTORY + "/0")]
	public async Task AHistoryRead_ShowsNeitherTheMemberNorTheValue(string route)
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(Store());
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client.GetAsync(new Uri(route, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Contains("TurnStarted", body, StringComparison.Ordinal);
		Assert.DoesNotContain("globalResults", body, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain(VALUE, body, StringComparison.Ordinal);
	}

	[Fact]
	public async Task TheClientsPage_ShowsNeitherAndKeepsTheSequenceNumbers()
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(Store());
		using HttpClient client = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(client);

		using ApiResponse<IReadOnlyList<WorkflowHistoryEventResponse>> page = await api
			.GetWorkflowHistoryPageAsync("default", "i", "e", pageSize: 2, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal([0, 1], page.Content!.Select(static recorded => recorded.SequenceNumber));
		Assert.Equal("1", Assert.Single(page.Headers!.GetValues("X-Next-Sequence")));
		Assert.All(page.Content!, static recorded =>
		{
			string raw = recorded.Raw!.Value.GetRawText();
			Assert.DoesNotContain("globalResults", raw, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain(VALUE, raw, StringComparison.Ordinal);
		});
	}

	[Fact]
	public async Task TheStoreRoute_PassesTheStoredTextUnchanged()
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EnableStore"] = "true";
		using WorkflowApiFactory factory = new(settings);
		using WebApplicationFactory<Program> host = factory.WithStore(Store());
		using HttpClient client = host.CreateClient();

		IReadOnlyList<WorkflowHistoryEnvelope>? body = await client
			.GetFromJsonAsync<IReadOnlyList<WorkflowHistoryEnvelope>>(new Uri("/v1/api/default/store/state/i/executions/e/history", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(TURN, body![0].Payload);
	}

	private static FakeWorkflowStore Store() => new()
	{
		History =
		[
			new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = TURN },
			new WorkflowHistoryEnvelope { SequenceNumber = 1, Payload = TURN },
		],
	};
}
