// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves the store plane's claim routes are genuinely long-poll-shaped over the HTTP hop, not just correct in
/// isolation: an empty-queue claim blocks near the full <c>receiveTimeout</c> rather than busy-polling or returning
/// immediately, and a claim already in flight returns promptly once work arrives — the server-side LISTEN/NOTIFY
/// latency optimization <c>ListenNotifyRegressionTests</c> proves at the PostgreSQL layer survives being fronted by
/// an HTTP endpoint, rather than being masked by request/response buffering or a busy-poll loop on either side of
/// the wire.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="HttpStorePostgreSqlCollection"/>.</param>
[Collection(nameof(HttpStorePostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class LongPollTimingTests(PostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Claim_NoWorkAvailable_BlocksNearTheFullReceiveTimeout()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		HttpWorkflowStore store = await HttpWorkflowStoreProvisioning.CreateStoreAsync(fixture, $"longpoll-{Guid.NewGuid():N}", cancellationToken).ConfigureAwait(true);
		await using (store.ConfigureAwait(false))
		{
			await store.CreateIfNotExistsAsync(cancellationToken).ConfigureAwait(true);
			await store.StartAsync(cancellationToken).ConfigureAwait(true);

			TimeSpan receiveTimeout = TimeSpan.FromSeconds(3);
			Stopwatch stopwatch = Stopwatch.StartNew();
			WorkflowClaim? claim = await store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, receiveTimeout, cancellationToken).ConfigureAwait(true);
			stopwatch.Stop();

			Assert.Null(claim);
			// A generous lower bound (half the requested wait), not an exact one - real wall-clock timing across an
			// HTTP hop and a container has jitter; the point is distinguishing "genuinely waited" from "returned
			// immediately," not asserting a precise duration.
			Assert.True(
				stopwatch.Elapsed >= receiveTimeout / 2,
				$"Expected the claim to block near {receiveTimeout}, but it returned after only {stopwatch.Elapsed}.");
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Claim_WorkArrivesWhileWaiting_ReturnsPromptly()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string hubName = $"longpoll-{Guid.NewGuid():N}";
		HttpWorkflowStore store = await HttpWorkflowStoreProvisioning.CreateStoreAsync(fixture, hubName, cancellationToken).ConfigureAwait(true);
		await using (store.ConfigureAwait(false))
		{
			await store.CreateIfNotExistsAsync(cancellationToken).ConfigureAwait(true);
			await store.StartAsync(cancellationToken).ConfigureAwait(true);

			TaskCompletionSource attempted = new(TaskCreationOptions.RunContinuationsAsynchronously);
			using MeterListener listener = ListenForAClaimAttempt(attempted);
			// Longer than the two waits below together, so that the second one ends before the window does however late the
			// first attempt was seen.
			TimeSpan receiveTimeout = TimeSpan.FromSeconds(30);
			Task<WorkflowClaim?> claimTask = store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, receiveTimeout, cancellationToken);

			// Work arrives only once the server has looked and found none, so the claim that finds it is one that waited.
			await attempted.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(true);

			string instanceId = $"{nameof(Claim_WorkArrivesWhileWaiting_ReturnsPromptly)}-{Guid.NewGuid():N}";
			await store.CreateWorkflowAsync(new CreateWorkflowRequest
			{
				InstanceId = instanceId,
				ExecutionId = Guid.NewGuid().ToString("N"),
				ExecutionCreatedAt = DateTime.UtcNow,
				Name = "LongPollTestWorkflow",
				Version = "1.0",
				StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
				DedupeStatuses = [],
			}, cancellationToken).ConfigureAwait(true);

			// Bounded below what is left of the window, which rules out "fell through to the end of the long-poll window and
			// happened to find it": that wait times out here.
			WorkflowClaim? claim = await claimTask.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(true);

			Assert.NotNull(claim);
			Assert.Equal(instanceId, claim.InstanceId);
		}
	}

	// The PostgreSQL store behind the host records every claim command it has run. The classes of this assembly that reach a
	// database do not run in parallel, so the command is the one of this test's claim.
	private static MeterListener ListenForAClaimAttempt(TaskCompletionSource attempted)
	{
		MeterListener listener = new()
		{
			InstrumentPublished = static (instrument, meterListener) =>
			{
				if (instrument.Name == "workflow.store.postgresql.command.duration")
				{
					meterListener.EnableMeasurementEvents(instrument);
				}
			},
		};
		listener.SetMeasurementEventCallback<double>((_, _, tags, _) =>
		{
			foreach (KeyValuePair<string, object?> tag in tags)
			{
				if (tag.Value is "claim_workflow")
				{
					attempted.TrySetResult();
				}
			}
		});
		listener.Start();

		return listener;
	}
}
