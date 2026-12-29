// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// <see cref="EventRelay.IsServedAsync"/> reads the worker registry as its documentation says: only a worker that is not
/// stale and lists the relay counts, and a hub without a registry is taken to serve it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EventRelayServedTests
{
	[Fact]
	public async Task WithoutARegistry_ItCountsAsServed()
		=> Assert.True(await EventRelay.IsServedAsync(registry: null, TestContext.Current.CancellationToken).ConfigureAwait(true));

	[Fact]
	public async Task WithARegistryThatCannotSay_ItCountsAsServed()
		=> Assert.True(await EventRelay.IsServedAsync(new FixedRegistry(null), TestContext.Current.CancellationToken).ConfigureAwait(true));

	[Theory]
	[InlineData(false, WorkflowDefinitionKind.Workflow, "Workflow/EventRelay", "V1", true)]
	[InlineData(true, WorkflowDefinitionKind.Workflow, "Workflow/EventRelay", "V1", false)]
	[InlineData(false, WorkflowDefinitionKind.Workflow, "Workflow/EventRelay", "V2", false)]
	[InlineData(false, WorkflowDefinitionKind.Workflow, "Workflow/EntityCall", "V1", false)]
	[InlineData(false, WorkflowDefinitionKind.Entity, "Workflow/EventRelay", "V1", false)]
	public async Task OnlyALiveWorkerThatListsTheRelayCounts(bool stale, WorkflowDefinitionKind kind, string name, string version, bool served)
	{
		FixedRegistry registry = new([Worker("other", stale: false), Worker("candidate", stale, new WorkflowDefinitionDescriptor { Kind = kind, Name = name, Version = version })]);

		Assert.Equal(served, await EventRelay.IsServedAsync(registry, TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task WithNoWorker_ItIsNotServed()
		=> Assert.False(await EventRelay.IsServedAsync(new FixedRegistry([]), TestContext.Current.CancellationToken).ConfigureAwait(true));

	private static WorkflowWorkerInfo Worker(string id, bool stale, params WorkflowDefinitionDescriptor[] definitions)
		=> new()
		{
			WorkerId = id,
			HeartbeatInterval = TimeSpan.FromSeconds(30),
			RegisteredAt = DateTime.UnixEpoch,
			LastHeartbeatAt = DateTime.UnixEpoch,
			IsStale = stale,
			Definitions = definitions,
		};

	private sealed class FixedRegistry(IReadOnlyList<WorkflowWorkerInfo>? workers) : IWorkflowWorkerRegistry
	{
		public Task<IReadOnlyList<WorkflowWorkerInfo>?> ListWorkersAsync(CancellationToken cancellationToken = default)
			=> Task.FromResult(workers);

		public Task RegisterWorkerAsync(WorkflowWorkerRegistration registration, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();

		public Task<bool> HeartbeatWorkerAsync(string workerId, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();

		public Task RemoveWorkerAsync(string workerId, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();
	}
}
