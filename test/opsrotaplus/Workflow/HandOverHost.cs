// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.OpsRotaPlus.Workflow.Escalation;
using GoldBull.OpsRotaPlus.Workflow.HandOver;
using GoldBull.Workflow;
using GoldBull.Workflow.History;
using GoldBull.Workflow.Store;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>Runs the hand-over workflow as a host registers it, on the in-memory store with a clock the test moves.</summary>
internal sealed class HandOverHost : IAsyncDisposable
{
	public static readonly Guid OverrideId = Guid.Parse("11111111-2222-3333-4444-555555555555");

	public static readonly Guid NewUserId = Guid.Parse("66666666-7777-8888-9999-aaaaaaaaaaaa");

	public static readonly Guid ReplacedUserId = Guid.Parse("bbbbbbbb-7777-8888-9999-aaaaaaaaaaaa");

	private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

	private readonly ServiceProvider _provider;
	private readonly OffsetTimeProvider _clock;
	private readonly CancellationTokenSource _limit;

	private HandOverHost(ServiceProvider provider, OffsetTimeProvider clock, CancellationTokenSource limit, FakeProviders providers, FakeOverrides overrides)
	{
		_provider = provider;
		_clock = clock;
		_limit = limit;
		Providers = providers;
		Overrides = overrides;
	}

	public FakeProviders Providers { get; }

	public FakeOverrides Overrides { get; }

	private WorkflowClient Client => _provider.GetRequiredService<WorkflowClient>();

	public static async Task<HandOverHost> StartAsync(FakeProviders providers)
	{
		CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(60));
		OffsetTimeProvider clock = new();
		FakeOverrides overrides = new();
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(clock);
		services.AddLogging();
		services.AddSingleton<IOpsRotaPlusOverrideStore>(overrides);
		services.AddSingleton(Data());
		services.AddSingleton<IOpsRotaPlusContactResolver>(new Contacts());
		services.AddSingleton<IOpsRotaPlusEmailNotificationService>(providers);
		services.AddInMemoryWorkflowStore(static options => options.HubName = "default");
		services.AddWorkflowWorker(static builder => builder.AddOpsRotaPlusEscalationWorkflow());
		services.Configure<OpsRotaPlusStepsOptions>(static options => options.AllowNoFallbackGroup = true);
		services.AddWorkflowClient();
		services.AddOpsRotaPlusAlertService();

		HandOverHost host = new(services.BuildServiceProvider(), clock, limit, providers, overrides);
		await host._provider.GetRequiredService<WorkflowWorker>().StartAsync(limit.Token).ConfigureAwait(false);

		return host;
	}

	public Task NotifyAsync(bool cancelled, params Guid[] recipients)
		=> _provider.GetRequiredService<IOpsRotaPlusHandOverNotifier>().NotifyAsync(
			new HandOverNotice { OverrideId = OverrideId, RecipientIds = recipients, Cancelled = cancelled },
			_limit.Token);

	public async Task WaitForSendsAsync(int count)
	{
		long started = TimeProvider.System.GetTimestamp();

		while (Providers.Sent.Count < count)
		{
			Assert.True(TimeProvider.System.GetElapsedTime(started) < _patience, "Timed out waiting for a send.");
			await Task.Delay(TimeSpan.FromMilliseconds(20), _limit.Token).ConfigureAwait(false);
		}
	}

	// Waits for the notice to end. Moving the clock gets past the waits between retries, but it also outlives the lock of a
	// step that is running, which then runs twice; a notice that needs no retry is waited for with the clock left alone.
	public async Task<WorkflowStatus> ElapseToTheEndAsync(bool cancelled, bool moveClock = true)
	{
		string instanceId = HandOverNames.InstanceId(OverrideId, cancelled);
		long started = TimeProvider.System.GetTimestamp();

		while (true)
		{
			WorkflowSnapshot? state = await Client.GetStateAsync(instanceId, executionId: null, _limit.Token).ConfigureAwait(false);

			if (state is not null && state.Status is not (WorkflowStatus.Pending or WorkflowStatus.Running))
			{
				return state.Status;
			}

			Assert.True(TimeProvider.System.GetElapsedTime(started) < _patience, "Timed out waiting for the notice to end.");

			if (moveClock)
			{
				_clock.Advance(TimeSpan.FromMinutes(2));
			}

			await Task.Delay(TimeSpan.FromMilliseconds(50), _limit.Token).ConfigureAwait(false);
		}
	}

	public async Task<IReadOnlyList<string>> HistoryAsync(bool cancelled)
	{
		string instanceId = HandOverNames.InstanceId(OverrideId, cancelled);
		WorkflowSnapshot? state = await Client.GetStateAsync(instanceId, executionId: null, _limit.Token).ConfigureAwait(false);
		IReadOnlyList<WorkflowHistoryEnvelope> history = await _provider.GetRequiredService<IWorkflowStore>()
			.GetHistoryEventsAsync(instanceId, state!.Instance.ExecutionId!, _limit.Token)
			.ConfigureAwait(false);

		return [.. history.Select(static entry => entry.Payload)];
	}

	public async ValueTask DisposeAsync()
	{
		await _provider.GetRequiredService<WorkflowWorker>().StopAsync(forced: true, CancellationToken.None).ConfigureAwait(false);
		await _provider.DisposeAsync().ConfigureAwait(false);
		_limit.Dispose();
	}

	private static IOpsRotaPlusDataOperations Data()
		=> RotaData.Create<IOpsRotaPlusDataOperations>();

	internal sealed class FakeOverrides : IOpsRotaPlusOverrideStore
	{
		private readonly ConcurrentQueue<Guid> _notified = new();

		public DateTime? CancelledAt { get; set; }

		public IReadOnlyList<Guid> Notified => [.. _notified];

		public Task<OnCallOverride?> GetAsync(Guid id, CancellationToken cancellationToken = default)
			=> Task.FromResult<OnCallOverride?>(new OnCallOverride
			{
				Id = OverrideId,
				AssignmentGroupId = OverrideId,
				ReplacedUserId = ReplacedUserId,
				UserId = NewUserId,
				StartTime = new DateTime(2099, 3, 1, 8, 0, 0, DateTimeKind.Utc),
				EndTime = new DateTime(2099, 3, 2, 8, 0, 0, DateTimeKind.Utc),
				CancelledAt = CancelledAt,
				CreatedAt = new DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc),
				CreatedBy = "ada",
			});

		public Task<bool> MarkNotifiedAsync(Guid id, CancellationToken cancellationToken = default)
		{
			_notified.Enqueue(id);
			return Task.FromResult(true);
		}

		public Task<Guid> CreateAsync(OnCallOverrideCreateRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<OnCallOverride>> ListAsync(DateTime rangeStart, DateTime rangeEnd, Guid? assignmentGroupId = null, bool includeCancelled = false, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();

		public Task<bool> CancelAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<Guid>> GetOnCallAsync(Guid assignmentGroupId, DateTime at, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	private sealed class Contacts : IOpsRotaPlusContactResolver
	{
		public Task<string?> ResolveUserAddressAsync(Guid userId, NotificationType channel, CancellationToken cancellationToken = default)
			=> Task.FromResult<string?>(channel != NotificationType.Email ? null : userId == NewUserId ? "new@example.com" : "ada@example.com");

		public Task<string?> ResolveGroupAddressAsync(Guid groupId, NotificationType channel, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
