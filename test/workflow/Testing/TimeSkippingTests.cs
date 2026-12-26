// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Testing;

/// <summary>Tests that a wait moves the clock over what waits for a time, and only over that.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TimeSkippingTests
{
	private const string SCHEDULE_ID = "hourly-greeting";

	// Far longer than any run here takes, so a clock that moved this much was moved on purpose.
	private static readonly TimeSpan _slack = TimeSpan.FromHours(1);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task WaitForCompletionAsync_WorkflowOnALongTimer_CompletesInRealSeconds()
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			long started = TimeProvider.System.GetTimestamp();

			// Twenty timers of a week each, one after the other, so that a skip that sometimes runs early shows up.
			for (int run = 0; run < 20; run++)
			{
				DateTimeOffset before = environment.UtcNow;

				Greeting? greeting = await environment.RunAsync<Greeting>("Reminder", "1", new Person { Name = "Ada" }, Ct).ConfigureAwait(true);

				Assert.Equal("Hello, Ada", greeting?.Text);
				Assert.InRange(environment.UtcNow - before, TimeSpan.FromDays(7), TimeSpan.FromDays(7) + _slack);
			}

			Assert.InRange(TimeProvider.System.GetElapsedTime(started), TimeSpan.Zero, TimeSpan.FromSeconds(20));
		}
	}

	// No entity is registered, so nothing ever takes the signal. That must not hold the clock back.
	[Fact]
	public async Task RunAsync_AfterASignalToAnEntityThatIsNotRegistered_StillSkips()
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			DateTimeOffset before = environment.UtcNow;

			Greeting? greeting = await environment.RunAsync<Greeting>("Signalling", "1", new Person { Name = "Ada" }, Ct).ConfigureAwait(true);
			await environment.RunToIdleAsync(Ct).ConfigureAwait(true);

			Assert.Equal("Hello, Ada", greeting?.Text);
			Assert.InRange(environment.UtcNow - before, TimeSpan.FromDays(7), TimeSpan.FromDays(7) + _slack);
		}
	}

	[Fact]
	public async Task RunAsync_StepRetriedAfterADay_SkipsTheDelay()
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			DateTimeOffset before = environment.UtcNow;

			Greeting? greeting = await environment.RunAsync<Greeting>("Persistent", "1", new Person { Name = "Ada" }, Ct).ConfigureAwait(true);

			// The step fails once, and the retry is due a day later.
			Assert.Equal("Hello, Ada", greeting?.Text);
			Assert.InRange(environment.UtcNow - before, TimeSpan.FromDays(1), TimeSpan.FromDays(1) + _slack);
		}
	}

	[Fact]
	public async Task RunAsync_StepRacingAShortTimer_DoesNotMoveTheClockWhileTheStepRuns()
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			DateTimeOffset before = environment.UtcNow;

			Greeting? greeting = await environment.RunAsync<Greeting>("Racing", "1", new Person { Name = "Ada" }, Ct).ConfigureAwait(true);

			// The step takes real time and the timer is a minute away. The step wins unless the clock jumps.
			Assert.Equal("Hello, Ada", greeting?.Text);
			Assert.InRange(environment.UtcNow - before, TimeSpan.Zero, TimeSpan.FromSeconds(30));
		}
	}

	[Fact]
	public async Task WaitForCompletionAsync_EventRaisedBetweenTwoWaits_IsDeliveredBeforeAnyTimer()
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync("Listening", "1", new Person(), Ct).ConfigureAwait(true);
			await environment.RunToIdleAsync(Ct).ConfigureAwait(true);
			DateTimeOffset before = environment.UtcNow;

			await environment.Client.RaiseEventAsync(instance.InstanceId, "go", input: null, Ct).ConfigureAwait(true);
			Greeting? greeting = await ResultAsync(environment, instance).ConfigureAwait(true);

			// The event beats the timeout of a day. Only the two days the workflow waits after it are skipped.
			Assert.Equal("heard", greeting?.Text);
			Assert.InRange(environment.UtcNow - before, TimeSpan.FromDays(2) - _slack, TimeSpan.FromDays(2) + _slack);
		}
	}

	[Fact]
	public async Task WaitForCompletionAsync_ApprovalNobodyDecides_SkipsToItsTimeout()
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			Greeting? greeting = await environment.RunAsync<Greeting>("Approval", "1", new Person(), Ct).ConfigureAwait(true);

			Assert.Equal(nameof(ApprovalDecision.TimeOut), greeting?.Text);
		}
	}

	[Fact]
	public async Task WaitForCompletionAsync_DelayedStart_SkipsToTheStartTime()
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			DateTimeOffset startAt = environment.UtcNow.AddDays(3);
			WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync(
				"later", "Greeting", "1", new Person { Name = "Ada" }, new StartWorkflowOptions { StartAt = startAt.UtcDateTime }, Ct).ConfigureAwait(true);

			Greeting? greeting = await ResultAsync(environment, instance).ConfigureAwait(true);

			Assert.Equal("Hello, Ada", greeting?.Text);
			Assert.InRange(environment.UtcNow, startAt, startAt + _slack);
		}
	}

	[Fact]
	public async Task AdvanceAsync_PastSomeTimers_FiresThoseInTheOrderTheyComeDue()
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync("Staged", "1", new Person(), Ct).ConfigureAwait(true);

			await environment.AdvanceAsync(TimeSpan.FromDays(2), Ct).ConfigureAwait(true);
			WorkflowSnapshot? between = await environment.Client.GetStateAsync(instance.InstanceId, cancellationToken: Ct).ConfigureAwait(true);

			// Of the timers at one, three and four days only the first is due.
			Assert.Equal(WorkflowStatus.Running, between?.Status);
			Assert.Equal("\"1\"", between?.CustomStatus);

			await environment.AdvanceAsync(TimeSpan.FromDays(5), Ct).ConfigureAwait(true);
			WorkflowSnapshot state = await environment.WaitForCompletionAsync(instance.InstanceId, Ct).ConfigureAwait(true);

			// Each firing saw the clock at its own due time, not at the time advanced to.
			Assert.Equal("\"1,3,4\"", state.CustomStatus);
		}
	}

	[Fact]
	public async Task AdvanceAsync_ANegativeTime_Throws()
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => environment.AdvanceAsync(TimeSpan.FromTicks(-1), Ct)).ConfigureAwait(true);
		}
	}

	// The unregistered workflow is put back with a delay of real engine time. Nothing may jump over that delay.
	[Fact]
	public async Task WaitForCompletionAsync_UnregisteredWorkflow_FailsWithinTheRealTimeLimit()
	{
		WorkflowTestEnvironment environment = await StartAsync(new WorkflowTestEnvironmentOptions { RealTimeout = TimeSpan.FromSeconds(2) }).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync("Nobody", "1", new Person(), Ct).ConfigureAwait(true);
			DateTimeOffset before = environment.UtcNow;

			await Assert.ThrowsAsync<WorkflowTestException>(() => environment.WaitForCompletionAsync(instance.InstanceId, Ct)).ConfigureAwait(true);

			Assert.InRange(environment.UtcNow - before, TimeSpan.Zero, TimeSpan.FromSeconds(30));
		}
	}

	[Fact]
	public async Task WaitForCompletionAsync_WithAutoSkipOff_LeavesTheTimerUntilAdvanceAsync()
	{
		WorkflowTestEnvironment environment = await StartAsync(
			new WorkflowTestEnvironmentOptions { AutoSkip = false, RealTimeout = TimeSpan.FromSeconds(1) }).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync("Reminder", "1", new Person { Name = "Ada" }, Ct).ConfigureAwait(true);
			DateTimeOffset before = environment.UtcNow;

			await Assert.ThrowsAsync<WorkflowTestException>(() => environment.WaitForCompletionAsync(instance.InstanceId, Ct)).ConfigureAwait(true);
			Assert.InRange(environment.UtcNow - before, TimeSpan.Zero, _slack);

			await environment.AdvanceAsync(TimeSpan.FromDays(7), Ct).ConfigureAwait(true);
			Greeting? greeting = await ResultAsync(environment, instance).ConfigureAwait(true);

			Assert.Equal("Hello, Ada", greeting?.Text);
		}
	}

	[Fact]
	public async Task AdvanceAsync_WithASchedule_StartsARunAtEveryDueTime()
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			DateTimeOffset before = environment.UtcNow;
			await CreateHourlyScheduleAsync(environment).ConfigureAwait(true);

			await environment.AdvanceAsync(TimeSpan.FromMinutes(210), Ct).ConfigureAwait(true);

			// Three due times lie within three and a half hours, and each run is created at its own, not at the end.
			IReadOnlyList<DateTime> created = await RunTimesAsync(environment).ConfigureAwait(true);
			Assert.Equal(3, created.Count);
			for (int index = 0; index < created.Count; index++)
			{
				DateTime due = before.UtcDateTime.AddHours(index + 1);
				Assert.InRange(created[index], due, due.AddMinutes(10));
			}
		}
	}

	[Fact]
	public async Task WaitForCompletionAsync_WithASchedule_NeverStartsAScheduledRun()
	{
		WorkflowTestEnvironment environment = await StartAsync(new WorkflowTestEnvironmentOptions { RealTimeout = TimeSpan.FromSeconds(1) }).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			await CreateHourlyScheduleAsync(environment).ConfigureAwait(true);
			WorkflowInstanceId waiting = await environment.Client.StartWorkflowAsync("Waiting", "1", new Person(), Ct).ConfigureAwait(true);
			DateTimeOffset before = environment.UtcNow;

			// Nothing but the schedule has a time to come, and a wait does not jump to it.
			await Assert.ThrowsAsync<WorkflowTestException>(() => environment.WaitForCompletionAsync(waiting.InstanceId, Ct)).ConfigureAwait(true);
			Assert.InRange(environment.UtcNow - before, TimeSpan.Zero, TimeSpan.FromMinutes(30));

			// A wait that skips a week passes many due times. None of them starts a run while it waits.
			await environment.RunAsync<Greeting>("Reminder", "1", new Person(), Ct).ConfigureAwait(true);
			await environment.RunToIdleAsync(Ct).ConfigureAwait(true);
			Assert.Empty(await RunTimesAsync(environment).ConfigureAwait(true));

			await environment.AdvanceAsync(TimeSpan.FromHours(1), Ct).ConfigureAwait(true);
			Assert.NotEmpty(await RunTimesAsync(environment).ConfigureAwait(true));
		}
	}

	private static Task<WorkflowTestEnvironment> StartAsync(WorkflowTestEnvironmentOptions? options = null)
		=> WorkflowTestEnvironment.StartAsync(TimeSkippingWorkflows.Register, options, Ct);

	private static async Task<Greeting?> ResultAsync(WorkflowTestEnvironment environment, WorkflowInstanceId instance)
	{
		WorkflowSnapshot state = await environment.WaitForCompletionAsync(instance.InstanceId, Ct).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Completed, state.Status);
		return (Greeting?)JsonPayloadSerializer.Default.Deserialize(state.Output, typeof(Greeting));
	}

	private static async Task CreateHourlyScheduleAsync(WorkflowTestEnvironment environment)
		=> await environment.Client.CreateScheduleAsync(
			new WorkflowScheduleDefinition
			{
				Id = SCHEDULE_ID,
				WorkflowName = "Greeting",
				WorkflowVersion = "1",
				Input = JsonPayloadSerializer.Default.Serialize(new Person { Name = "Ada" }),
				Interval = TimeSpan.FromHours(1),
			},
			cancellationToken: Ct).ConfigureAwait(true);

	// When each run of the schedule was created, earliest first.
	private static async Task<IReadOnlyList<DateTime>> RunTimesAsync(WorkflowTestEnvironment environment)
	{
		WorkflowSchedule? schedule = await environment.Client.GetScheduleAsync(SCHEDULE_ID, Ct).ConfigureAwait(true);
		List<DateTime> created = [];
		foreach (string instanceId in schedule!.RecentInstanceIds)
		{
			WorkflowSnapshot? state = await environment.Client.GetStateAsync(instanceId, cancellationToken: Ct).ConfigureAwait(true);
			created.Add(state!.CreatedTime);
		}

		created.Sort();
		return created;
	}
}
