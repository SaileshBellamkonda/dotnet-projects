// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers;

/// <summary>
/// How an error of a start is classified. The expectations come from the trigger contract: a store that is away or wrongly
/// set up is never the fault of the message, a refusal of the message is, and any other error counts against the message
/// only when the store still answers a read.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "A test has no context to leave.")]
public sealed class StartFailureDispatchTests
{
	/// <summary>A store that is away or wrongly set up is never the fault of the message.</summary>
	/// <param name="error">What the creation of the instance throws.</param>
	[Theory]
	[InlineData(typeof(TransientWorkflowStoreException))]
	[InlineData(typeof(WorkflowStoreConfigurationException))]
	[InlineData(typeof(HubNotFoundException))]
	[InlineData(typeof(TimeoutException))]
	[InlineData(typeof(IOException))]
	[InlineData(typeof(HttpRequestException))]
	[InlineData(typeof(System.Net.Sockets.SocketException))]
	[InlineData(typeof(OperationCanceledException))]
	public async Task Dispatch_ErrorOfTheStore_IsUnavailable(Type error)
		=> Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Unavailable), await DispatchWithCreateFaultAsync(error));

	/// <summary>A message the client refuses can never be handled.</summary>
	/// <param name="error">What the creation of the instance throws.</param>
	[Theory]
	[InlineData(typeof(ArgumentException))]
	[InlineData(typeof(ArgumentOutOfRangeException))]
	[InlineData(typeof(System.ComponentModel.DataAnnotations.ValidationException))]
	public async Task Dispatch_RefusalOfTheMessage_IsRejected(Type error)
		=> Assert.Equal(
			new WorkflowTriggerResult(WorkflowTriggerOutcome.Rejected, WorkflowTriggerReasons.START_REFUSED),
			await DispatchWithCreateFaultAsync(error));

	[Fact]
	public async Task Dispatch_OtherErrorWhileReadsFail_IsUnavailable()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync();
		host.Faults.Create = new InvalidOperationException("Broken.");
		host.Faults.Read = new InvalidOperationException("Broken.");

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Unavailable), result);
	}

	/// <summary>
	/// Verifies that one bad message is seen as such, also when reading its own id fails too: the probe reads another id.
	/// </summary>
	[Fact]
	public async Task Dispatch_ClientThatThrowsForOneMessage_FailsThatMessageOnly()
	{
		string bad = TriggerTestHost.DerivedId("bad");
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(
			clientFault: (_, args) => args?[0] is string id && id == bad ? new InvalidOperationException("Broken.") : null);

		WorkflowTriggerResult failed = await host.DispatchAsync(TriggerTestHost.Message(messageId: "bad"));
		WorkflowTriggerResult next = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Failed), failed);
		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Accepted), next);
	}

	/// <summary>The instance that held the id can be purged before it is read.</summary>
	[Fact]
	public async Task Dispatch_IdTakenByAnInstanceThatIsGone_IsUnavailable()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(clientFault: static (method, _)
			=> method.Name == nameof(IWorkflowClient.StartWorkflowAsync) ? new WorkflowInstanceAlreadyExistsException("Taken.") : null);

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Unavailable), result);
	}

	[Fact]
	public async Task Dispatch_Cancellation_IsThrown()
	{
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(clientFault: (method, _) =>
		{
			if (method.Name != nameof(IWorkflowClient.StartWorkflowAsync))
			{
				return null;
			}

			stop.Cancel();
			return new OperationCanceledException(stop.Token);
		});

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.DispatchUntilAsync(TriggerTestHost.Message(), stop.Token));
	}

	private static async Task<WorkflowTriggerResult> DispatchWithCreateFaultAsync(Type error)
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync();
		host.Faults.Create = (Exception)Activator.CreateInstance(error)!;

		return await host.DispatchAsync(TriggerTestHost.Message());
	}
}
