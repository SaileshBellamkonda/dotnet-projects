// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.Workflow.Store;

using Microsoft.Extensions.Configuration;

using static GoldBull.Workflow.Steps.Rest.RestStepsServer;

namespace GoldBull.Workflow.Steps.Rest;

// A worker with the in-memory store: the steps a built-in connector registers, what the registry lists, what the history holds.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConnectorWorkflowTests
{
	private const string MARKER = "zq9markersecret";

	[Theory]
	[InlineData(null, "Rest/shop/get")]
	[InlineData("orders", "orders/Rest/shop/get")]
	public async Task AWorkflow_CallsTheStep_AndTheHistoryHoldsTheConnectionNameAndNoSecret(string? serviceKey, string step)
	{
		using RestStepsServer server = new();
		server.Respond = static _ => Answer($$"""{"echo":"{{MARKER}}","id":1}""", "200 OK", "Set-Cookie: c=" + MARKER);
		ConcurrentQueue<string> log = new();

		(WorkflowSnapshot state, IReadOnlyList<WorkflowHistoryEnvelope> history, IReadOnlyList<WorkflowWorkerInfo> workers) =
			await RunAsync(server, serviceKey, new CallInput { Step = step, Version = "V3" }, log).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, state.Status);
		Assert.Contains("\"status\":200", JsonNode.Parse(state.Output!)!.ToJsonString().Replace("\\u0022", "\"", StringComparison.Ordinal), StringComparison.Ordinal);
		Assert.Contains(history, entry => entry.Payload.Contains("crm", StringComparison.Ordinal));
		Assert.DoesNotContain(history, entry => entry.Payload.Contains(MARKER, StringComparison.Ordinal));
		Assert.DoesNotContain(log, line => line.Contains(MARKER, StringComparison.Ordinal));

		IReadOnlyList<WorkflowStepDescriptor> steps = Assert.Single(workers).Steps;
		string prefix = serviceKey is null ? "Rest/shop/" : $"{serviceKey}/Rest/shop/";
		Assert.Equal([prefix + "create", prefix + "get"], steps.Select(descriptor => descriptor.Name).Order(StringComparer.Ordinal));
		WorkflowStepDescriptor get = Assert.Single(steps, descriptor => descriptor.Name == prefix + "get");
		Assert.Equal(("V3", "Get an item", "Reads one item.", true), (get.Version, get.Label, get.Description, get.ConnectionsMarked));
		JsonNode input = JsonNode.Parse(get.InputSchema!)!;
		Assert.Equal("http", input["properties"]!["connection"]!["x-connection"]!.GetValue<string>());
		Assert.Equal("string", input["properties"]!["arguments"]!["properties"]!["id"]!["type"]!.GetValue<string>());
		Assert.Null(input["properties"]!["idempotencyKey"]);
		Assert.Equal(["connection", "arguments"], input["required"]!.AsArray().Select(name => name!.GetValue<string>()));
		Assert.Equal("integer", JsonNode.Parse(get.OutputSchema!)!["properties"]!["body"]!["type"]!.GetValue<string>());
		WorkflowStepDescriptor create = Assert.Single(steps, descriptor => descriptor.Name == prefix + "create");
		Assert.NotNull(JsonNode.Parse(create.InputSchema!)!["properties"]!["idempotencyKey"]);
		Assert.Equal(["connection"], JsonNode.Parse(create.InputSchema!)!["required"]!.AsArray().Select(name => name!.GetValue<string>()));
	}

	// The pipeline would send a failed request again, and the workflow's policy retries everything: neither may for a write without a key.
	[Fact]
	public async Task AKeylessWriteThatFails_IsSentOnceUnderARetryPolicy()
	{
		using RestStepsServer server = new();
		server.Respond = static _ => Answer("{}", "503 Service Unavailable");

		(WorkflowSnapshot state, _, _) = await RunAsync(server, null, new CallInput { Step = "Rest/shop/create", Version = "V3", Retry = true }, []).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Failed, state.Status);
		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task AStepOfAVersionTheWorkerDoesNotHave_Fails()
	{
		using RestStepsServer server = new();

		(WorkflowSnapshot state, _, _) = await RunAsync(server, null, new CallInput { Step = "Rest/shop/get", Version = "V4" }, []).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Failed, state.Status);
		Assert.Empty(server.Requests);
	}

	private static async Task<(WorkflowSnapshot State, IReadOnlyList<WorkflowHistoryEnvelope> History, IReadOnlyList<WorkflowWorkerInfo> Workers)> RunAsync(
		RestStepsServer server, string? serviceKey, CallInput input, ConcurrentQueue<string> log)
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(60));
		ServiceCollection services = new();
		services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(new Lines(log)));
		services.AddConnections(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
		{
			["Connections:crm:Type"] = "http",
			["Connections:crm:BaseAddress"] = server.Address,
			["Connections:crm:Network:AllowLoopback"] = "true",
			["Connections:crm:Auth:Kind"] = "Bearer",
			["Connections:crm:Auth:Token"] = MARKER,
			["Connections:crm:Retry:Delay"] = "00:00:00.010",
		}).Build());
		services.AddInMemoryWorkflowStore(static options => options.HubName = "default");
		services.AddWorkflowWorker(builder => builder.AddRestConnector(Shop(), serviceKey).AddAnnotatedWorkflowsFrom(typeof(CallWorkflow)));
		services.AddWorkflowClient();
		ServiceProvider provider = services.BuildServiceProvider();
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = provider.ConfigureAwait(true);
		foreach (IHostedService hosted in provider.GetServices<IHostedService>())
		{
			await hosted.StartAsync(limit.Token).ConfigureAwait(true);
		}

		WorkflowClient client = provider.GetRequiredService<WorkflowClient>();
		IWorkflowStore store = provider.GetRequiredService<IWorkflowStore>();
		WorkflowInstanceId started = await client.StartWorkflowAsync("Rest/CallTest", "V1", input, limit.Token).ConfigureAwait(true);
		WorkflowSnapshot state = (await client.WaitForCompletionAsync(started.InstanceId, executionId: null, TimeSpan.FromSeconds(30), limit.Token).ConfigureAwait(true))!;
		IReadOnlyList<WorkflowHistoryEnvelope> history = await store.GetHistoryEventsAsync(started.InstanceId, started.ExecutionId!, limit.Token).ConfigureAwait(true);
		IReadOnlyList<WorkflowWorkerInfo> workers = (await ((IWorkflowWorkerRegistry)store).ListWorkersAsync(limit.Token).ConfigureAwait(true))!;
		foreach (IHostedService hosted in provider.GetServices<IHostedService>())
		{
			await hosted.StopAsync(limit.Token).ConfigureAwait(true);
		}

		return (state, history, workers);
	}

	private static RestConnectorDefinition Shop() => new()
	{
		Format = 1,
		Name = "shop",
		Version = 3,
		ConnectionType = "http",
		Operations = new Dictionary<string, RestOperationDefinition>
		{
			["get"] = new()
			{
				Label = "Get an item",
				Description = "Reads one item.",
				Method = "GET",
				Path = "v1/items/{id}",
				Input = JsonElement.Parse("""{"type":"object","properties":{"id":{"type":"string"}},"required":["id"]}"""),
				Output = new RestOutputDefinition { Select = "body.id", Schema = JsonElement.Parse("""{"type":"integer"}""") },
			},
			["create"] = new() { Method = "POST", Path = "v1/items", IdempotencyHeader = "Idempotency-Key" },
		},
	};

	private sealed record CallInput : BaseInput
	{
		public required string Step { get; init; }

		public required string Version { get; init; }

		public bool Retry { get; init; }
	}

	private sealed record CallResult : BaseResult
	{
		public JsonElement Answer { get; init; }
	}

	[SuppressMessage("Performance", "CA1812", Justification = "Found by reflection over its attribute.")]
	[Workflow(Name = "Rest/CallTest", Version = "V1")]
	private sealed class CallWorkflow : WorkflowBase<CallInput, CallResult>
	{
		protected override async Task<CallResult> ExecuteAsync(WorkflowRunContext context, CallInput input)
		{
			Dictionary<string, object> arguments = input.Step.EndsWith("/get", StringComparison.Ordinal) ? new() { ["id"] = "1" } : [];
			Task<JsonElement> Call() => context.ScheduleStep<JsonElement>(input.Step, input.Version, "crm", arguments);
			JsonElement answer = input.Retry
				? await context.RetryAsync(new StepRetryPolicy(TimeSpan.FromSeconds(1), 3), Call).ConfigureAwait(true)
				: await Call().ConfigureAwait(true);
			return new CallResult { Answer = answer };
		}
	}

	private sealed class Lines(ConcurrentQueue<string> lines) : ILoggerProvider, ILogger
	{
		public ILogger CreateLogger(string categoryName) => this;

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> lines.Enqueue($"{formatter(state, exception)} {exception}");

		public void Dispose()
		{
		}
	}
}
