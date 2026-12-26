// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Workflow.Attributes;
using GoldBull.Workflow.History;
using GoldBull.Workflow.Store;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>Covers <c>Http/Send</c> as a workflow calls it, against a local server, and what the history keeps of it.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HttpStepsWorkflowTests
{
	private const string TOKEN = "zq9secretvalue";

	// The connection admits the step by its registered name, so the step has to be given the name it runs as.
	[Fact]
	public async Task AWorkflow_SendsThroughAConnection_AndTheHistoryHoldsNoSecret()
	{
		using CancellationTokenSource limit = new(TimeSpan.FromSeconds(60));
		using HttpStepsServer server = new(HttpStepsServer.Response("200 OK", "text/plain", "echo " + TOKEN));
		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
		{
			["Connections:crm:Type"] = "http",
			["Connections:crm:BaseAddress"] = server.Address,
			["Connections:crm:Network:AllowLoopback"] = "true",
			["Connections:crm:Auth:Kind"] = "Bearer",
			["Connections:crm:Auth:Token"] = TOKEN,
			["Connections:crm:AllowedSteps:0"] = "api/Http/Send",
		}).Build();
		ServiceCollection services = new();
		services.AddConnections(configuration);
		services.AddInMemoryWorkflowStore(static options => options.HubName = "default");
		services.AddWorkflowWorker(static builder => builder.AddHttpSteps("api").AddAnnotatedWorkflowsFrom(typeof(SendWorkflow)));
		services.AddWorkflowClient();
		await using ServiceProvider provider = services.BuildServiceProvider();
		WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();
		WorkflowClient client = provider.GetRequiredService<WorkflowClient>();
		IWorkflowStore store = provider.GetRequiredService<IWorkflowStore>();
		await worker.StartAsync(limit.Token).ConfigureAwait(true);

		WorkflowInstanceId started = await client.StartWorkflowAsync("Http/SendTest", "V1", new SendInput(), limit.Token).ConfigureAwait(true);
		WorkflowSnapshot? state = await client.WaitForCompletionAsync(started.InstanceId, executionId: null, TimeSpan.FromSeconds(30), limit.Token).ConfigureAwait(true);
		IReadOnlyList<WorkflowHistoryEnvelope> history = await store.GetHistoryEventsAsync(started.InstanceId, started.ExecutionId!, limit.Token).ConfigureAwait(true);
		await worker.StopAsync(forced: true, limit.Token).ConfigureAwait(true);

		Assert.NotNull(state);
		Assert.Equal(WorkflowStatus.Completed, state.Status);
		Assert.Contains("echo [redacted]", state.Output, StringComparison.Ordinal);
		Assert.DoesNotContain(history, entry => entry.Payload.Contains(TOKEN, StringComparison.Ordinal));
	}

	[SuppressMessage("Performance", "CA1812", Justification = "Deserialized by the engine.")]
	private sealed record SendInput : BaseInput;

	private sealed record SendResult : BaseResult
	{
		public HttpResultV1? Reply { get; init; }
	}

	[SuppressMessage("Performance", "CA1812", Justification = "Found by reflection over its attribute.")]
	[Workflow(Name = "Http/SendTest", Version = "V1")]
	private sealed class SendWorkflow : WorkflowBase<SendInput, SendResult>
	{
		protected override async Task<SendResult> ExecuteAsync(WorkflowRunContext context, SendInput input)
			=> new SendResult { Reply = await context.CreateClient<IHttpSteps>("api").SendV1Async(new HttpSendRequestV1("crm", "GET", "x")).ConfigureAwait(true) };
	}
}
