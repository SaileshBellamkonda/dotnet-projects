// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers;

/// <summary>
/// The raise event action. The expectations come from the rules of the trigger contract: the event reaches a running
/// instance of the configured workflow once, through the hidden relay workflow; a relay id is the derived id and an attempt
/// number, with three attempts in all; a missing target is waited for; and a relay that no worker runs is not started.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "A test has no context to leave.")]
public sealed class RaiseEventDispatchTests
{
	[Fact]
	public async Task Dispatch_ForAWaitingTarget_DeliversTheEvent()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(Raise, withWorker: true);
		await host.Client.StartWorkflowAsync("order-1", "Orders", "V1", new EmptyInput(), host.Token);

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());
		WorkflowSnapshot target = await host.FinishedAsync("order-1");
		WorkflowTriggerResult again = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Accepted), result);
		Assert.Equal(WorkflowStatus.Completed, target.Status);
		Assert.Equal("order-1", (string?)JsonNode.Parse(target.Output!)!["event"]!["body"]!["orderId"]);
		Assert.Equal(Duplicate, again);
		Assert.True((await host.StateAsync(Relay(1)))!.IsHidden);
		Assert.Null(await host.StateAsync(Relay(2)));
	}

	[Fact]
	public async Task Dispatch_ForAWaitingTarget_PutsTheConfiguredFairnessKeyOnTheRelay()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(
			static options =>
			{
				Raise(options);
				options.FairnessKey = "tenant-a";
			},
			withWorker: true);
		await host.Client.StartWorkflowAsync("order-1", "Orders", "V1", new EmptyInput(), host.Token);

		await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal("tenant-a", (await host.StateAsync(Relay(1)))!.FairnessKey);
	}

	[Fact]
	public async Task Dispatch_ForARepeatedMessage_TargetReceivesTheEventOnce()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(
			static options =>
			{
				Raise(options);
				options.WorkflowName = "Ledger";
			},
			withWorker: true);
		await host.Client.StartWorkflowAsync("order-1", "Ledger", "V1", new EmptyInput(), host.Token);

		WorkflowTriggerResult first = await host.DispatchAsync(TriggerTestHost.Message());
		WorkflowTriggerResult second = await host.DispatchAsync(TriggerTestHost.Message());
		await host.FinishedAsync(Relay(1));
		await host.Client.RaiseEventAsync("order-1", "closed", new EmptyInput(), host.Token);
		await host.FinishedAsync("order-1");

		Assert.Equal(Accepted, first);
		Assert.Equal(Duplicate, second);
		Assert.Equal(["paid", "closed"], await host.EventsReceivedAsync("order-1"));
	}

	[Fact]
	public async Task Dispatch_WithAnInputProjection_RaisesTheProjection()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(
			static options =>
			{
				Raise(options);
				options.Input = "body.orderId";
			},
			withWorker: true);
		await host.Client.StartWorkflowAsync("order-1", "Orders", "V1", new EmptyInput(), host.Token);

		await host.DispatchAsync(TriggerTestHost.Message());
		WorkflowSnapshot target = await host.FinishedAsync("order-1");

		Assert.Equal("order-1", (string?)JsonNode.Parse(target.Output!)!["event"]);
	}

	/// <summary>
	/// The relay of the same message appears after the dispatcher has looked for it, which is what a second consumer of the
	/// message does: the relay id is then taken, and the message counts as delivered.
	/// </summary>
	[Fact]
	public async Task Dispatch_WhenTheRelayAppearsMeanwhile_IsADuplicate()
	{
		TriggerTestHost? running = null;
		bool taken = false;
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(Raise, clientFault: (method, args) =>
		{
			if (!taken && method.Name == nameof(IWorkflowClient.GetStateAsync) && args?[0] is "order-1")
			{
				taken = true;
				Take(running!, Relay(1));
			}

			return null;
		});
		running = host;
		await host.Client.StartWorkflowAsync("order-1", "Orders", "V1", new EmptyInput(), host.Token);

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.True(taken);
		Assert.Equal(Duplicate, result);
		Assert.Null(await host.StateAsync(Relay(2)));
	}

	/// <summary>An id that is taken while nothing can be read under it proves no delivery, so the message is kept.</summary>
	[Fact]
	public async Task Dispatch_WhenTheRelayIdIsTakenButNeverReadable_IsUnavailable()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(Raise, clientFault: static (method, args) =>
			method.Name == nameof(IWorkflowClient.StartWorkflowAsync) && args?[1] is WorkflowConstants.WORKFLOW_EVENT_RELAY_NAME
				? new WorkflowInstanceAlreadyExistsException("Taken.")
				: null);
		await host.Client.StartWorkflowAsync("order-1", "Orders", "V1", new EmptyInput(), host.Token);

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Unavailable), result);
	}

	[Fact]
	public async Task Dispatch_AfterAFailedRelay_DeliversWithTheNextAttempt()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(Raise, withWorker: true);
		await FailRelayAsync(host, 1);
		await host.Client.StartWorkflowAsync("order-1", "Orders", "V1", new EmptyInput(), host.Token);

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());
		WorkflowSnapshot target = await host.FinishedAsync("order-1");
		WorkflowTriggerResult again = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(Accepted, result);
		Assert.Equal(WorkflowStatus.Completed, target.Status);
		Assert.True((await host.StateAsync(Relay(2)))!.IsHidden);
		Assert.Equal(Duplicate, again);
		Assert.Null(await host.StateAsync(Relay(3)));
	}

	/// <summary>A purged first attempt must not hide a later one.</summary>
	[Fact]
	public async Task Dispatch_WhenOnlyALaterRelayExists_IsADuplicate()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(Raise);
		await host.Client.StartWorkflowAsync(Relay(2), "Orders", "V1", new EmptyInput(), host.Token);

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(Duplicate, result);
		Assert.Null(await host.StateAsync(Relay(1)));
	}

	/// <summary>
	/// Five minutes of retries with a delay that starts at a second, doubles and stops at a minute: 1 + 2 + 4 + 8 + 16 + 32 +
	/// 60 + 60 + 60 seconds, and the 57 that are left.
	/// </summary>
	[Fact]
	public async Task Dispatch_ForAMissingTarget_IsRejectedAfterTheRetryTime()
	{
		SkippingTimeProvider time = new();
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(
			static options =>
			{
				Raise(options);
				options.MissingTargetRetry = TimeSpan.FromMinutes(5);
				options.Backoff.InitialDelay = TimeSpan.FromSeconds(1);
				options.Backoff.MaxDelay = TimeSpan.FromMinutes(1);
			},
			time: time);

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(Rejected(WorkflowTriggerReasons.TARGET_NOT_FOUND), result);
		Assert.Equal([1, 2, 4, 8, 16, 32, 60, 60, 60, 57], time.Waits.Select(static wait => (int)wait.TotalSeconds));
		Assert.Null(await host.StateAsync(Relay(1)));
	}

	[Fact]
	public async Task Dispatch_WithoutARetryTime_LooksForTheTargetOnce()
	{
		int looks = 0;
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(
			static options =>
			{
				Raise(options);
				options.MissingTargetRetry = TimeSpan.Zero;
			},
			clientFault: (method, args) =>
			{
				if (method.Name == nameof(IWorkflowClient.GetStateAsync) && args?[0] is "order-1")
				{
					looks++;
				}

				return null;
			});

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(Rejected(WorkflowTriggerReasons.TARGET_NOT_FOUND), result);
		Assert.Equal(1, looks);
	}

	[Fact]
	public async Task Dispatch_ForALateTarget_DeliversTheEvent()
	{
		TaskCompletionSource lookedAgain = new(TaskCreationOptions.RunContinuationsAsynchronously);
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(Patient, withWorker: true, clientFault: SecondLook(lookedAgain));

		Task<WorkflowTriggerResult> dispatch = host.DispatchAsync(TriggerTestHost.Message());
		await Waiting(lookedAgain, dispatch, host);
		await host.Client.StartWorkflowAsync("order-1", "Orders", "V1", new EmptyInput(), host.Token);
		WorkflowTriggerResult result = await dispatch;
		WorkflowSnapshot target = await host.FinishedAsync("order-1");

		Assert.Equal(Accepted, result);
		Assert.Equal(WorkflowStatus.Completed, target.Status);
	}

	[Fact]
	public async Task Dispatch_CancelledWhileWaitingForTheTarget_Throws()
	{
		TaskCompletionSource lookedAgain = new(TaskCreationOptions.RunContinuationsAsynchronously);
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(Patient, clientFault: SecondLook(lookedAgain));
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(host.Token);

		Task<WorkflowTriggerResult> dispatch = host.DispatchUntilAsync(TriggerTestHost.Message(), stop.Token);
		await Waiting(lookedAgain, dispatch, host);
		await stop.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => dispatch);
		Assert.Null(await host.StateAsync(Relay(1)));
	}

	[Fact]
	public async Task Dispatch_ForATargetOfAnotherWorkflow_IsRejected()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(Raise);
		await host.Client.StartWorkflowAsync("order-1", "Failing", "V1", new EmptyInput(), host.Token);

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(Rejected(WorkflowTriggerReasons.OTHER_WORKFLOW), result);
		Assert.Null(await host.StateAsync(Relay(1)));
	}

	[Fact]
	public async Task Dispatch_ForAFinishedTarget_IsRejected()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(Raise, withWorker: true);
		await host.Client.StartWorkflowAsync("order-1", "Orders", "V1", new EmptyInput(), host.Token);
		await host.Client.RaiseEventAsync("order-1", "paid", new EmptyInput(), host.Token);
		await host.FinishedAsync("order-1");

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(Rejected(WorkflowTriggerReasons.TARGET_FINISHED), result);
	}

	[Fact]
	public async Task Dispatch_ForATerminatedTarget_IsRejected()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(Raise, withWorker: true);
		await host.Client.StartWorkflowAsync("order-1", "Orders", "V1", new EmptyInput(), host.Token);
		await host.Client.TerminateAsync("order-1", "Test.", host.Token);
		Assert.Equal(WorkflowStatus.Terminated, (await host.FinishedAsync("order-1")).Status);

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(Rejected(WorkflowTriggerReasons.TARGET_FINISHED), result);
	}

	[Fact]
	public async Task Dispatch_ForAFailedTarget_IsRejected()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(
			static options =>
			{
				Raise(options);
				options.WorkflowName = "Failing";
			},
			withWorker: true);
		await host.Client.StartWorkflowAsync("order-1", "Failing", "V1", new EmptyInput(), host.Token);
		Assert.Equal(WorkflowStatus.Failed, (await host.FinishedAsync("order-1")).Status);

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(Rejected(WorkflowTriggerReasons.TARGET_FINISHED), result);
	}

	/// <summary>An entity address, no id at all and an id the instance id rule refuses.</summary>
	[Theory]
	[InlineData("""{"orderId":"@counter@k"}""")]
	[InlineData("""{"other":1}""")]
	[InlineData("""{"orderId":"  "}""")]
	[InlineData("""{"orderId":"order 1"}""")]
	public async Task Dispatch_ForAnUnusableTargetId_IsRejected(string body)
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(Raise);

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message(body));

		Assert.Equal(Rejected(WorkflowTriggerReasons.INVALID_INSTANCE_ID), result);
	}

	/// <summary><c>abs</c> of a string is an invalid-type error in JMESPath.</summary>
	[Fact]
	public async Task Dispatch_TargetExpressionThatFails_IsRejected()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(static options =>
		{
			Raise(options);
			options.InstanceIdExpression = "abs(body.orderId)";
		});

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(Rejected(WorkflowTriggerReasons.EXPRESSION_FAILED), result);
	}

	[Fact]
	public async Task Dispatch_AfterThreeFailedRelays_IsRejected()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(Raise, withWorker: true);
		for (int attempt = 1; attempt <= 3; attempt++)
		{
			await FailRelayAsync(host, attempt);
		}

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(Rejected(WorkflowTriggerReasons.DISPATCH_FAILED), result);
		Assert.Null(await host.StateAsync(Relay(4)));
	}

	/// <summary>The bare store has a worker registry and no worker, so the relay is unserved.</summary>
	[Fact]
	public async Task Dispatch_WhenNoWorkerRunsTheRelay_IsUnavailable()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(Raise, bareStore: true);
		await host.Client.StartWorkflowAsync("order-1", "Orders", "V1", new EmptyInput(), host.Token);

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Unavailable), result);
		Assert.Null(await host.StateAsync(Relay(1)));
	}

	[Theory]
	[InlineData(typeof(TransientWorkflowStoreException), WorkflowTriggerOutcome.Unavailable, null)]
	[InlineData(typeof(ArgumentException), WorkflowTriggerOutcome.Rejected, WorkflowTriggerReasons.START_REFUSED)]
	[InlineData(typeof(InvalidOperationException), WorkflowTriggerOutcome.Failed, null)]
	public async Task Dispatch_WhenTheRelayCannotBeCreated_ClassifiesTheError(Type error, WorkflowTriggerOutcome outcome, string? reason)
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(Raise);
		await host.Client.StartWorkflowAsync("order-1", "Orders", "V1", new EmptyInput(), host.Token);
		host.Faults.Create = (Exception)Activator.CreateInstance(error)!;

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(new WorkflowTriggerResult(outcome, reason), result);
	}

	private static WorkflowTriggerResult Accepted => new(WorkflowTriggerOutcome.Accepted);

	private static WorkflowTriggerResult Duplicate => new(WorkflowTriggerOutcome.Duplicate);

	private static void Raise(WorkflowTriggerOptions options)
	{
		options.Action = WorkflowTriggerAction.RaiseEvent;
		options.EventName = "paid";
		options.InstanceIdExpression = "body.orderId";
	}

	// A target that is waited for far longer than a test takes to create it or to give up.
	private static void Patient(WorkflowTriggerOptions options)
	{
		Raise(options);
		options.MissingTargetRetry = TimeSpan.FromMinutes(5);
	}

	// Completes the source when the target is looked for a second time, so the dispatcher is then waiting for it.
	private static Func<MethodInfo, object?[]?, Exception?> SecondLook(TaskCompletionSource lookedAgain)
	{
		int looks = 0;
		return (method, args) =>
		{
			if (method.Name == nameof(IWorkflowClient.GetStateAsync) && args?[0] is "order-1" && Interlocked.Increment(ref looks) == 2)
			{
				lookedAgain.TrySetResult();
			}

			return null;
		};
	}

	// Fails at once, rather than hanging, when the dispatch ends without ever waiting.
	private static async Task Waiting(TaskCompletionSource lookedAgain, Task<WorkflowTriggerResult> dispatch, TriggerTestHost host)
		=> Assert.Same(lookedAgain.Task, await Task.WhenAny(lookedAgain.Task, dispatch).WaitAsync(host.Token));

	/// <summary>The relay id of the default message.</summary>
	private static string Relay(int attempt)
		=> string.Create(CultureInfo.InvariantCulture, $"{TriggerTestHost.DerivedId("m-1")}:{attempt}");

	// The in-memory store answers at once, so this does not block.
	private static void Take(TriggerTestHost host, string instanceId)
		=> host.Client.StartWorkflowAsync(instanceId, "Orders", "V1", new EmptyInput(), host.Token).GetAwaiter().GetResult();

	private static async Task FailRelayAsync(TriggerTestHost host, int attempt)
	{
		await host.Client.StartWorkflowAsync(Relay(attempt), "Failing", "V1", new EmptyInput(), host.Token);
		Assert.Equal(WorkflowStatus.Failed, (await host.FinishedAsync(Relay(attempt))).Status);
	}

	private static WorkflowTriggerResult Rejected(string reason) => new(WorkflowTriggerOutcome.Rejected, reason);
}
