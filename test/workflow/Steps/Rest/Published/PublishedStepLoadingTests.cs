// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Workflow.History;
using GoldBull.Workflow.Store;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Steps.Rest.Published;

// Which stored version a published step runs, and when it sends nothing.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PublishedStepLoadingTests
{
	[Fact]
	public async Task AVersionPublishedAfterStart_Runs()
	{
		using PublishedHost host = new();
		ServiceProvider worker = await host.StartWorkerAsync(host.Connection("crm", PublishedHost.STEP)).ConfigureAwait(true);
		await host.PublishAsync(PublishedHost.Document()).ConfigureAwait(true);

		(WorkflowSnapshot state, _) = await host.CallAsync(worker).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, state.Status);
		Assert.Single(host.Server.Requests);
	}

	// Retired lets running instances finish; blocked stops the next call, with no restart in between.
	[Fact]
	public async Task ARetiredVersion_Runs_AndABlockedOne_SendsNothing()
	{
		using PublishedHost host = new();
		await host.PublishAsync(PublishedHost.Document()).ConfigureAwait(true);
		ServiceProvider worker = await host.StartWorkerAsync(host.Connection("crm", PublishedHost.STEP)).ConfigureAwait(true);
		await host.SetStatusAsync(WorkflowConnectorStatus.Retired).ConfigureAwait(true);
		(WorkflowSnapshot retired, _) = await host.CallAsync(worker).ConfigureAwait(true);

		await host.SetStatusAsync(WorkflowConnectorStatus.Blocked).ConfigureAwait(true);
		(WorkflowSnapshot blocked, _) = await host.CallAsync(worker).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, retired.Status);
		Assert.Equal(WorkflowStatus.Failed, blocked.Status);
		Assert.Contains("blocked", blocked.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
		Assert.Single(host.Server.Requests);
	}

	[Fact]
	public async Task ABlockBetweenTwoCallsOfOneRun_StopsTheSecond()
	{
		using PublishedHost host = new();
		await host.PublishAsync(PublishedHost.Document()).ConfigureAwait(true);
		ServiceProvider worker = await host.StartWorkerAsync(host.Connection("crm", PublishedHost.STEP)).ConfigureAwait(true);

		// The service is asked by the first call only, so the block lands between the two.
		host.Server.Respond = _ =>
		{
			host.SetStatusAsync(WorkflowConnectorStatus.Blocked).GetAwaiter().GetResult();
			return RestStepsServer.Answer("""{"id":1}""", "200 OK");
		};

		(WorkflowSnapshot state, _) = await host.CallAsync(worker, calls: 2).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Failed, state.Status);
		Assert.Single(host.Server.Requests);
	}

	// A hub can hold more versions than a worker keeps parsed: the oldest goes and is read again when it is next called.
	[Fact]
	public async Task TheParsedDefinitions_AreBounded()
	{
		using PublishedHost host = new();
		(IPublishingTestStore store, FaultingStore fault) = FaultingStore.Around(host.Store());
		for (int version = 1; version <= RestPublishedConnectors.MAX_CACHED_VERSIONS + 1; version++)
		{
			await host.PublishAsync(PublishedHost.Document(version: version), version: version).ConfigureAwait(true);
		}

		RestPublishedConnectors connectors = new();
		for (int version = 1; version <= RestPublishedConnectors.MAX_CACHED_VERSIONS + 1; version++)
		{
			await connectors.LoadAsync(store, "crm", version, host.Token).ConfigureAwait(true);
		}

		fault.Reads.Clear();
		await connectors.LoadAsync(store, "crm", RestPublishedConnectors.MAX_CACHED_VERSIONS + 1, host.Token).ConfigureAwait(true);
		await connectors.LoadAsync(store, "crm", 1, host.Token).ConfigureAwait(true);

		Assert.Collection(fault.Reads, Assert.NotNull, Assert.Null);
	}

	// Only {connector}/{operation} and V{n} address a version; every other spelling is a step the worker does not have.
	[Theory]
	[InlineData("RestPublished/crm/get", "V2")]
	[InlineData("RestPublished/other/get", "V1")]
	[InlineData("RestPublished/crm/delete", "V1")]
	[InlineData("RestPublished/crm/GET", "V1")]
	[InlineData("RestPublished/crm", "V1")]
	[InlineData("RestPublished/crm/get/more", "V1")]
	[InlineData("RestPublished//get", "V1")]
	[InlineData("RestPublished/crm/get", "1")]
	[InlineData("RestPublished/crm/get", "v1")]
	[InlineData("RestPublished/crm/get", "V01")]
	[InlineData("RestPublished/crm/get", "V0")]
	[InlineData("RestPublished/crm/get", "V+1")]
	[InlineData("RestPublished/crm/get", "V99999999999")]
	public async Task ANameOrVersionThatAddressesNothing_FailsWithoutARequest(string step, string version)
	{
		using PublishedHost host = new();
		await host.PublishAsync(PublishedHost.Document()).ConfigureAwait(true);
		ServiceProvider worker = await host.StartWorkerAsync(host.Connection("crm", "*")).ConfigureAwait(true);

		(WorkflowSnapshot state, _) = await host.CallAsync(worker, step, version).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Failed, state.Status);
		Assert.Empty(host.Server.Requests);
	}

	// The store does not check the format, so a row is checked again by the loader, and has to say what it is stored as.
	[Theory]
	[InlineData("""{"format":9}""")]
	[InlineData("not json")]
	[InlineData("""{"format":1,"name":"crm","version":1,"connectionType":"http","operations":{"get":{"method":"GET","path":"https://elsewhere.invalid/x"}}}""")]
	[InlineData("""{"format":1,"name":"other","version":1,"connectionType":"http","operations":{"get":{"method":"GET","path":"v1/items"}}}""")]
	[InlineData("""{"format":1,"name":"crm","version":2,"connectionType":"http","operations":{"get":{"method":"GET","path":"v1/items"}}}""")]
	public async Task ADocumentTheLoaderRefuses_FailsWithoutARequest(string document)
	{
		using PublishedHost host = new();
		await host.PublishAsync(document).ConfigureAwait(true);
		ServiceProvider worker = await host.StartWorkerAsync(host.Connection("crm", PublishedHost.STEP)).ConfigureAwait(true);

		(WorkflowSnapshot state, _) = await host.CallAsync(worker).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Failed, state.Status);
		Assert.Empty(host.Server.Requests);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ADocumentThatDoesNotMatchItsHash_OrIsMissing_FailsWithoutARequest(bool leftOut)
	{
		using PublishedHost host = new();
		await host.PublishAsync(PublishedHost.Document()).ConfigureAwait(true);
		(IPublishingTestStore store, FaultingStore fault) = FaultingStore.Around(host.Store());
		WorkflowConnectorVersion row = (await ((IWorkflowConnectorStore)host.Store()).GetConnectorAsync("crm", 1, cancellationToken: host.Token).ConfigureAwait(true))!;
		string? document = leftOut ? null : PublishedHost.Document(path: "v1/other");
		fault.Read = (_, _, _) => Task.FromResult<WorkflowConnectorVersion?>(row with { Document = document });
		ServiceProvider worker = await host.StartWorkerAsync(host.Connection("crm", PublishedHost.STEP), store).ConfigureAwait(true);

		(WorkflowSnapshot state, _) = await host.CallAsync(worker).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Failed, state.Status);
		Assert.Empty(host.Server.Requests);
	}

	// The status is read on every call; the document only travels until the worker holds it.
	[Fact]
	public async Task ASecondCall_NamesTheHashItHolds()
	{
		using PublishedHost host = new();
		await host.PublishAsync(PublishedHost.Document()).ConfigureAwait(true);
		(IPublishingTestStore store, FaultingStore fault) = FaultingStore.Around(host.Store());
		ServiceProvider worker = await host.StartWorkerAsync(host.Connection("crm", PublishedHost.STEP), store).ConfigureAwait(true);
		await host.CallAsync(worker).ConfigureAwait(true);
		fault.Reads.Clear();

		(WorkflowSnapshot state, _) = await host.CallAsync(worker).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, state.Status);
		Assert.Contains(WorkflowConnectorVersion.ComputeSha256(PublishedHost.Document()), fault.Reads);
		Assert.DoesNotContain(null, fault.Reads);
	}

	// A refused access or a missing thing gives the same answer on every attempt, so the step fails at once.
	// 42883 is PostgreSQL's code for a routine the schema does not have, which the provider does not class as configuration.
	[Theory]
	[InlineData("configuration")]
	[InlineData("hub")]
	[InlineData("routine")]
	public async Task AStoreThatCannotServeTheConnector_FailsAtOnce(string failure)
	{
		using PublishedHost host = new();
		(IPublishingTestStore store, FaultingStore fault) = FaultingStore.Around(host.Store());
		Exception thrown = failure switch
		{
			"configuration" => new WorkflowStoreConfigurationException("refused"),
			"hub" => new HubNotFoundException("gone"),
			_ => new WorkflowStoreException("function does not exist", "42883"),
		};
		fault.Read = (_, _, _) => Task.FromException<WorkflowConnectorVersion?>(thrown);
		ServiceProvider worker = await host.StartWorkerAsync(host.Connection("crm", PublishedHost.STEP), store).ConfigureAwait(true);

		(WorkflowSnapshot state, _) = await host.CallAsync(worker).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Failed, state.Status);
		Assert.Single(fault.Reads);
		Assert.Empty(host.Server.Requests);
	}

	// Anything else may pass: the work item is left for redelivery and history records nothing for the attempts.
	[Fact]
	public async Task AStoreErrorThatMayPass_IsDeliveredAgain_WithoutAHistoryEvent()
	{
		using PublishedHost host = new();
		await host.PublishAsync(PublishedHost.Document()).ConfigureAwait(true);
		(IPublishingTestStore store, FaultingStore fault) = FaultingStore.Around(host.Store());
		int attempts = 0;
		fault.Read = (_, _, _) => Interlocked.Increment(ref attempts) <= 3
			? Task.FromException<WorkflowConnectorVersion?>(attempts == 2 ? new TimeoutException() : new TransientWorkflowStoreException("busy"))
			: null;
		ServiceProvider worker = await host.StartWorkerAsync(host.Connection("crm", PublishedHost.STEP), store).ConfigureAwait(true);

		(WorkflowSnapshot state, IReadOnlyList<WorkflowHistoryEnvelope> history) = await host.CallAsync(worker).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, state.Status);
		Assert.Equal(4, attempts);
		Assert.DoesNotContain(history, entry => entry.Payload.Contains("busy", StringComparison.Ordinal));
		Assert.Single(host.Server.Requests);
	}

	// 300 is the delivery limit of a published step name; the claim after it fails the step.
	[Fact]
	public async Task AStoreThatStaysUnreadable_FailsTheStepAfterThePublishedDeliveryLimit()
	{
		using PublishedHost host = new();
		(IPublishingTestStore store, FaultingStore fault) = FaultingStore.Around(host.Store());
		fault.Read = static (_, _, _) => Task.FromException<WorkflowConnectorVersion?>(new TransientWorkflowStoreException("busy"));
		ServiceProvider worker = await host.StartWorkerAsync(host.Connection("crm", PublishedHost.STEP), store).ConfigureAwait(true);

		(WorkflowSnapshot state, _) = await host.CallAsync(worker).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Failed, state.Status);
		Assert.Equal(300, fault.Reads.Count);
		Assert.Empty(host.Server.Requests);
	}

	private static Task<WorkflowConnectorVersion?> Cancelled(Action cancel, CancellationToken token)
	{
		cancel();
		return Task.FromCanceled<WorkflowConnectorVersion?>(token);
	}

	// A listing that is cancelled must not start over, or a slow store with many versions never gets a list published.
	[Fact]
	public async Task ACancelledListing_IsContinuedByTheNextOne()
	{
		using PublishedHost host = new();
		(IPublishingTestStore store, FaultingStore fault) = FaultingStore.Around(host.Store());
		await host.PublishAsync(PublishedHost.Document(version: 1), version: 1).ConfigureAwait(true);
		await host.PublishAsync(PublishedHost.Document(version: 2), version: 2).ConfigureAwait(true);
		RestPublishedCatalog catalog = new(new RestPublishedConnectors(), WorkflowPublishedSteps.PREFIX);
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(host.Token);
		int reads = 0;
		Action cancel = cancellation.Cancel;
		CancellationToken cancelled = cancellation.Token;
		fault.Read = (_, _, _) => Interlocked.Increment(ref reads) == 2 ? Cancelled(cancel, cancelled) : null;
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => catalog.ListAsync(store, NullLogger.Instance, cancellation.Token)).ConfigureAwait(true);
		fault.Reads.Clear();

		IReadOnlyList<WorkflowStepDescriptor> steps = await catalog.ListAsync(store, NullLogger.Instance, host.Token).ConfigureAwait(true);

		Assert.Single(fault.Reads);
		Assert.Equal(["V1", "V2"], steps.Select(static step => step.Version).Distinct().Order());
	}
}
