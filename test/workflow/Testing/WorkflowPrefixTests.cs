// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Testing;

/// <summary>Tests that the environment runs and the replayer replays a workflow that only a prefix answers, as a worker does.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowPrefixTests
{
	private const string PREFIX = "Definition/";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	// The result of the workflow is its name and version, so a replay that reads neither does not match the history.
	[Fact]
	public async Task Replay_ARecordedPrefixRun_Replays()
	{
		WorkflowHistory history = await RecordAsync().ConfigureAwait(true);

		WorkflowReplayResult result = new WorkflowReplayer(Register).Replay(history);

		Assert.Equal(new WorkflowReplayResult(WorkflowReplayOutcome.Replayed, Message: null, UsedRedactedHistory: false), result);
	}

	[Fact]
	public async Task Replay_APrefixRunWithoutThePrefix_IsUnknown()
	{
		WorkflowHistory history = await RecordAsync().ConfigureAwait(true);

		WorkflowReplayResult result = new WorkflowReplayer(static builder => builder.AddWorkflow(static _ => new NamingWorkflow(), "Other", "V1"))
			.Replay(history);

		Assert.Equal(WorkflowReplayOutcome.UnknownWorkflow, result.Outcome);
		Assert.Contains("'Definition/orders' (version 'V1')", result.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task WaitForCompletionAsync_PrefixRunThatWaits_IsNotDescribedAsUnregistered()
	{
		WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(
			Register,
			new WorkflowTestEnvironmentOptions { RealTimeout = TimeSpan.FromSeconds(1) },
			Ct).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync("Definition/orders", "V1", NamingWorkflow.WAIT, Ct).ConfigureAwait(true);

			WorkflowTestException failure = await Assert.ThrowsAsync<WorkflowTestException>(
				() => environment.WaitForCompletionAsync(instance.InstanceId, Ct)).ConfigureAwait(true);

			Assert.Contains("It waits for the events: go-on", failure.Message, StringComparison.Ordinal);
			Assert.DoesNotContain("is registered", failure.Message, StringComparison.Ordinal);
		}
	}

	private static void Register(IWorkflowWorkerBuilder builder)
		=> builder.AddWorkflowPrefix(PREFIX, static (_, _) => new NamingWorkflow());

	private static async Task<WorkflowHistory> RecordAsync()
	{
		WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(Register, cancellationToken: Ct).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync("Definition/orders", "V1", "go", Ct).ConfigureAwait(true);
			WorkflowSnapshot state = await environment.WaitForCompletionAsync(instance.InstanceId, Ct).ConfigureAwait(true);
			Assert.Equal("\"Definition/orders|V1\"", state.Output);
			return await environment.ExportHistoryAsync(instance.InstanceId, Ct).ConfigureAwait(true);
		}
	}

	private sealed class NamingWorkflow : WorkflowDefinition
	{
		internal const string WAIT = "wait";

		public override async Task<string?> Execute(WorkflowRunContext context, string? input)
		{
			if ((string?)context.PayloadSerializer.Deserialize(input, typeof(string)) == WAIT)
			{
				await context.ReceiveEvent<string>("go-on").ConfigureAwait(true);
			}

			return context.PayloadSerializer.Serialize($"{context.Name}|{context.Version}");
		}
	}
}
