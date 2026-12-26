// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Testing;

/// <summary>Tests that a wait that cannot finish says what it waits for, by name and never by content.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StalledWaitTests
{
	// An input that must not turn up in a message.
	private const string PRIVATE_NAME = "Ada-private";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task WaitForCompletionAsync_EventWithoutTimeout_NamesTheAwaitedEvent()
	{
		string message = await FailureMessageAsync("AwaitsEvent").ConfigureAwait(true);

		Assert.Contains("'AwaitsEvent' is Running", message, StringComparison.Ordinal);
		Assert.Contains("It waits for the events: phone-call", message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task WaitForCompletionAsync_UndecidedApprovalWithAutoSkipOff_NamesTheGroupAndSaysWhatIsDue()
	{
		string message = await FailureMessageAsync("Approval", autoSkip: false).ConfigureAwait(true);

		Assert.Contains("an approval of group 'leads'", message, StringComparison.Ordinal);
		Assert.Contains("AutoSkip is off", message, StringComparison.Ordinal);
		Assert.DoesNotContain("Greet them?", message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RunToIdleAsync_StepThatNeverReturns_NamesTheStep()
	{
		WorkflowTestEnvironment environment = await StartAsync(autoSkip: true).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync("Stuck", "1", new Person { Name = PRIVATE_NAME }, Ct).ConfigureAwait(true);

			WorkflowTestException failure = await Assert.ThrowsAsync<WorkflowTestException>(() => environment.RunToIdleAsync(Ct)).ConfigureAwait(true);

			Assert.Contains(instance.InstanceId, failure.Message, StringComparison.Ordinal);
			Assert.Contains("It waits for the steps: Hang", failure.Message, StringComparison.Ordinal);
			Assert.DoesNotContain(PRIVATE_NAME, failure.Message, StringComparison.Ordinal);
		}
	}

	[Fact]
	public async Task WaitForCompletionAsync_SubWorkflowThatIsNotRegistered_NamesIt()
	{
		string message = await FailureMessageAsync("ParentOfNobody").ConfigureAwait(true);

		Assert.Contains("'ParentOfNobody' is Running", message, StringComparison.Ordinal);
		Assert.Contains("No workflow 'Nobody' (version '1') is registered", message, StringComparison.Ordinal);
	}

	// The name is registered, the version is not.
	[Fact]
	public async Task WaitForCompletionAsync_VersionThatIsNotRegistered_NamesIt()
	{
		string message = await FailureMessageAsync("Greeting", version: "2").ConfigureAwait(true);

		Assert.Contains("No workflow 'Greeting' (version '2') is registered", message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task WaitForCompletionAsync_CallOfAnEntityThatIsNotRegistered_NamesIt()
	{
		string message = await FailureMessageAsync("AsksNobody").ConfigureAwait(true);

		Assert.Contains("No entity 'counter' is registered", message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task WaitForCompletionAsync_AnInstanceThatDoesNotExist_SaysSo()
	{
		WorkflowTestEnvironment environment = await StartAsync(autoSkip: true).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowTestException failure = await Assert.ThrowsAsync<WorkflowTestException>(
				() => environment.WaitForCompletionAsync("missing", Ct)).ConfigureAwait(true);

			Assert.Contains("No instance 'missing' exists", failure.Message, StringComparison.Ordinal);
		}
	}

	private static Task<WorkflowTestEnvironment> StartAsync(bool autoSkip)
		=> WorkflowTestEnvironment.StartAsync(
			Register,
			new WorkflowTestEnvironmentOptions { AutoSkip = autoSkip, RealTimeout = TimeSpan.FromSeconds(1) },
			Ct);

	private static async Task<string> FailureMessageAsync(string workflow, string version = "1", bool autoSkip = true)
	{
		WorkflowTestEnvironment environment = await StartAsync(autoSkip).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync(workflow, version, new Person { Name = PRIVATE_NAME }, Ct).ConfigureAwait(true);

			WorkflowTestException failure = await Assert.ThrowsAsync<WorkflowTestException>(
				() => environment.WaitForCompletionAsync(instance.InstanceId, Ct)).ConfigureAwait(true);

			Assert.StartsWith($"Instance '{instance.InstanceId}' did not finish within 1 seconds.", failure.Message, StringComparison.Ordinal);
			Assert.DoesNotContain(PRIVATE_NAME, failure.Message, StringComparison.Ordinal);
			return failure.Message;
		}
	}

	private static void Register(IWorkflowWorkerBuilder builder)
	{
		TimeSkippingWorkflows.Register(builder);
		builder
			.AddWorkflow(static _ => new AwaitsEventWorkflow(), "AwaitsEvent", "1")
			.AddWorkflow(static _ => new ParentOfNobodyWorkflow(), "ParentOfNobody", "1")
			.AddWorkflow(static _ => new AsksNobodyWorkflow(), "AsksNobody", "1");
	}

	private sealed class AwaitsEventWorkflow : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
			=> await context.ReceiveEvent<Greeting>("phone-call").ConfigureAwait(true);
	}

	private sealed class ParentOfNobodyWorkflow : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
			=> await context.CreateSubWorkflow<Greeting>("Nobody", "1", instanceId: null, input).ConfigureAwait(true);
	}

	private sealed class AsksNobodyWorkflow : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
			=> await context.CallEntityAsync<Greeting>("counter", "one", "Get", input).ConfigureAwait(true);
	}
}
