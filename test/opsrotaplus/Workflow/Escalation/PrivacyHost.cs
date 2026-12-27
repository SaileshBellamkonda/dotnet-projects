// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json.Nodes;

using GoldBull.Connections;
using GoldBull.OpsRotaPlus.Workflow.Internal;
using GoldBull.Workflow;
using GoldBull.Workflow.Engine;
using GoldBull.Workflow.History;
using GoldBull.Workflow.Store;

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// A host with the registered steps, workflow and alert service on the in-memory store, whose users, groups, webhook
/// connections and rules hold the seeded contact details.
/// </summary>
/// <remarks>
/// With failing providers every send, status call, webhook post, one contact lookup and one composed message throw with
/// the seeded values in their messages.
/// </remarks>
internal sealed class PrivacyHost : IAsyncDisposable
{
	public const string CONNECTION = "team-hook";

	public static readonly Guid GroupId = Guid.Parse("00000000-0000-0000-0000-0000000000a0");
	public static readonly Guid FallbackId = Guid.Parse("00000000-0000-0000-0000-0000000000c0");
	public static readonly Guid UserId = Guid.Parse("00000000-0000-0000-0000-000000000001");
	public static readonly Guid BrokenUserId = Guid.Parse("00000000-0000-0000-0000-000000000002");

	private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

	private static readonly NotificationType[] _channels =
	[
		NotificationType.Email, NotificationType.Sms, NotificationType.PhoneCall, NotificationType.PushNotification,
		NotificationType.Slack, NotificationType.MicrosoftTeams, NotificationType.Webhook,
	];

	private readonly ServiceProvider _provider;
	private readonly OffsetTimeProvider _clock;
	private readonly CancellationTokenSource _limit;

	private PrivacyHost(ServiceProvider provider, OffsetTimeProvider clock, CancellationTokenSource limit, FakeAlertStore alerts, FakeProviders providers, SeededConnections connections)
	{
		_provider = provider;
		_clock = clock;
		_limit = limit;
		Alerts = alerts;
		Providers = providers;
		Connections = connections;
	}

	public FakeAlertStore Alerts { get; }

	public FakeProviders Providers { get; }

	public SeededConnections Connections { get; }

	public CancellationToken Token => _limit.Token;

	public IOpsRotaPlusAlertService Service => _provider.GetRequiredService<IOpsRotaPlusAlertService>();

	private WorkflowClient Client => _provider.GetRequiredService<WorkflowClient>();

	public static async Task<PrivacyHost> StartAsync(
		bool providersFail,
		IReadOnlyList<AutomationRule> rules,
		int? resolveMinutes = null,
		IOpsRotaPlusAlertDeadlineSource? source = null)
	{
		CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(90));
		OffsetTimeProvider clock = new();
		FakeAlertStore alerts = new() { Clock = clock };
		FakeProviders providers = new() { CallStatus = PhoneCallStatus.Failed };

		// A text message that was accepted is asked about later, and that call fails in both cases.
		providers.Failure = address => providersFail || address == "sms-1" ? PrivacySeeds.Failure() : null;
		SeededConnections connections = new(providersFail);
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(clock);
		services.AddSingleton(AlertStore(alerts));
		services.AddSingleton(new SlaTable { Minutes = resolveMinutes }.Store);

		if (source is not null)
		{
			services.AddSingleton(source);
		}
		services.AddSingleton(Data(rules));
		services.AddSingleton<IOpsRotaPlusEmailNotificationService>(providers);
		services.AddSingleton<IOpsRotaPlusSmsNotificationService>(providers);
		services.AddSingleton<IOpsRotaPlusSmsStatusService>(providers);
		services.AddSingleton<IOpsRotaPlusPhoneCallNotificationService>(providers);
		services.AddSingleton<IOpsRotaPlusPushNotificationService>(providers);
		services.AddSingleton<IOpsRotaPlusSlackNotificationService>(providers);
		services.AddSingleton<IOpsRotaPlusTeamsNotificationService>(providers);
		services.AddSingleton<IConnectionSource>(connections);
		services.AddSingleton<IConnectionHttpClientProvider>(connections);
		services.AddSingleton<IOpsRotaPlusContactResolver>(provider => new Resolver(provider.GetRequiredService<IOpsRotaPlusDataOperations>(), providersFail));
		services.AddSingleton<IOpsRotaPlusMessageComposer>(new Composer(providersFail));
		services.AddInMemoryWorkflowStore(static options => options.HubName = "default");
		services.AddWorkflowWorker(static builder => builder
			.AddOpsRotaPlusSteps(static options =>
			{
				options.MaxRepeats = 0;
				options.DeliveryCheckAfter = TimeSpan.FromSeconds(30);
				options.FallbackGroupId = FallbackId;
				options.SlackChannels["ops"] = PrivacySeeds.SLACK_CHANNEL;
				options.AllowedAutomationWorkflows.Add(RepairWorkflow.NAME);
				options.AllowedAutomationWorkflows.Add(BrokenRepairWorkflow.NAME);
				options.AllowedAutomationWorkflows.Add(LeakyRepairWorkflow.NAME);

				foreach (NotificationType channel in _channels)
				{
					options.FallbackChannels.Add(channel);
				}
			})
			.AddOpsRotaPlusEscalationWorkflow()
			.AddAnnotatedWorkflowsFrom(typeof(RepairWorkflow))
			.AddAnnotatedWorkflowsFrom(typeof(BrokenRepairWorkflow))
			.AddAnnotatedWorkflowsFrom(typeof(LeakyRepairWorkflow))
			.AddAnnotatedWorkflowsFrom(typeof(SendEverythingWorkflow))
			.AddAnnotatedWorkflowsFrom(typeof(SendByNameWorkflow)));
		services.AddWorkflowClient();
		services.AddOpsRotaPlusAlertService();

		PrivacyHost host = new(services.BuildServiceProvider(), clock, limit, alerts, providers, connections);
		WorkflowWorker worker = host._provider.GetRequiredService<WorkflowWorker>();
		EscalationHost.SetTimeProvider(worker, clock);
		await worker.StartAsync(limit.Token).ConfigureAwait(false);
		return host;
	}

	public async Task StartWorkflowAsync(string name, string instanceId)
		=> _ = await Client.StartWorkflowAsync(instanceId, name, "V1", new RepairInput(), Token).ConfigureAwait(false);

	/// <summary>Moves the clock on until a condition holds.</summary>
	/// <param name="condition">The condition.</param>
	/// <param name="what">What is waited for, for the failure message.</param>
	/// <returns>A task that completes when the condition holds.</returns>
	public async Task ElapseUntilAsync(Func<Task<bool>> condition, string what)
	{
		long started = TimeProvider.System.GetTimestamp();

		while (!await condition().ConfigureAwait(false))
		{
			Assert.True(TimeProvider.System.GetElapsedTime(started) < _patience, $"Timed out waiting for {what}.");
			_clock.Advance(TimeSpan.FromSeconds(20));
			await Task.Delay(TimeSpan.FromMilliseconds(30), Token).ConfigureAwait(false);
		}
	}

	/// <summary>Moves the clock on until an instance has completed.</summary>
	/// <param name="instanceId">The instance.</param>
	/// <returns>A task that returns the recorded events of the instance.</returns>
	public async Task<IReadOnlyList<string>> CompleteAsync(string instanceId)
	{
		WorkflowStatus? status = null;

		await ElapseUntilAsync(async () =>
		{
			status = (await Client.GetStateAsync(instanceId, executionId: null, Token).ConfigureAwait(false))?.Status;
			return status is WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Terminated;
		}, instanceId).ConfigureAwait(false);

		IReadOnlyList<string> history = await HistoryAsync(instanceId).ConfigureAwait(false);
		Assert.True(status is WorkflowStatus.Completed || instanceId.StartsWith("opsrotaplus-automation-", StringComparison.Ordinal), $"{instanceId} ended {status}.");
		return history;
	}

	public async Task<IReadOnlyList<string>> HistoryAsync(string instanceId)
	{
		WorkflowSnapshot? state = await Client.GetStateAsync(instanceId, executionId: null, Token).ConfigureAwait(false);
		Assert.NotNull(state);
		IReadOnlyList<WorkflowHistoryEnvelope> history = await _provider.GetRequiredService<IWorkflowStore>()
			.GetHistoryEventsAsync(instanceId, state.Instance.ExecutionId!, Token)
			.ConfigureAwait(false);

		return [.. history.Select(entry => entry.Payload)];
	}

	public async ValueTask DisposeAsync()
	{
		await _provider.GetRequiredService<WorkflowWorker>().StopAsync(forced: true, CancellationToken.None).ConfigureAwait(false);
		await _provider.DisposeAsync().ConfigureAwait(false);
		Connections.Dispose();
		_limit.Dispose();
	}

	// The shared fake refuses rule claims, so this adds them and passes every other call on.
	private static IOpsRotaPlusAlertStore AlertStore(FakeAlertStore alerts)
	{
		Dictionary<string, Func<object?[], object?>> methods = typeof(IOpsRotaPlusAlertStore).GetMethods()
			.ToDictionary(method => method.Name, method => new Func<object?[], object?>(arguments => method.Invoke(alerts.Store, arguments)));
		HashSet<(Guid, Guid)> claimed = [];

		methods["ClaimAutomationRulesAsync"] = arguments =>
		{
			lock (claimed)
			{
				return Task.FromResult<IReadOnlyList<Guid>>(
					[.. ((IReadOnlyList<Guid>)arguments[2]!).Where(ruleId => claimed.Add(((Guid)arguments[0]!, ruleId)))]);
			}
		};

		return ScriptedProxy.Create<IOpsRotaPlusAlertStore>(methods, out _);
	}

	// The first group pages one person on every channel and then posts to the group; the fallback group has one level.
	private static IOpsRotaPlusDataOperations Data(IReadOnlyList<AutomationRule> rules)
	{
		JsonNode matches = new JsonObject { ["=="] = new JsonArray(new JsonObject { ["var"] = "contact" }, PrivacySeeds.EMAIL) };
		List<EscalationMatrix> levels = [];

		void Level(Guid group, NotificationType channel, Guid? userId, Guid? groupId)
			=> levels.Add(new EscalationMatrix
			{
				Id = Guid.CreateVersion7(),
				AssignmentGroupId = group,
				Level = levels.Count + 1,
				DelaySeconds = 60,
				Action = EscalationAction.Notify,
				TargetUserId = userId,
				TargetGroupId = groupId,
				NotificationType = channel,
				Conditions = matches.DeepClone(),
				IsActive = true,
				CreatedAt = DateTime.UnixEpoch,
				UpdatedAt = DateTime.UnixEpoch,
			});

		foreach (NotificationType channel in _channels)
		{
			Level(GroupId, channel, UserId, null);
		}

		Level(GroupId, NotificationType.Slack, null, GroupId);
		Level(GroupId, NotificationType.MicrosoftTeams, null, GroupId);
		Level(GroupId, NotificationType.Webhook, null, GroupId);
		Level(GroupId, NotificationType.Email, null, GroupId);
		Level(FallbackId, NotificationType.Email, UserId, null);

		Dictionary<Guid, User> users = new[] { UserId, BrokenUserId }.ToDictionary(id => id, id => new User
		{
			Id = id,
			UserId = "on-call",
			Email = PrivacySeeds.EMAIL,
			Phone = PrivacySeeds.PHONE,
			Metadata = new JsonObject
			{
				["pushRecipientId"] = PrivacySeeds.PUSH_ID,
				["slackChannelId"] = PrivacySeeds.SLACK_CHANNEL,
				["teamsChannelKey"] = PrivacySeeds.TEAMS_CHANNEL,
				["webhookConnection"] = CONNECTION,
				["note"] = PrivacySeeds.ALL,
			},
			IsActive = true,
			CreatedAt = DateTime.UnixEpoch,
			UpdatedAt = DateTime.UnixEpoch,
		});

		return ScriptedProxy.Create<IOpsRotaPlusDataOperations>(
			new Dictionary<string, Func<object?[], object?>>
			{
				["GetEscalationMatricesByAssignmentGroupIdAsync"] = arguments => Task.FromResult<IReadOnlyList<EscalationMatrix>>(
					[.. levels.Where(level => level.AssignmentGroupId == (Guid)arguments[0]!)]),
				["GetEscalationMatrixByIdAsync"] = arguments => Task.FromResult(levels.Find(level => level.Id == (Guid)arguments[0]!)),
				["GetUserByIdAsync"] = arguments => Task.FromResult(users.GetValueOrDefault((Guid)arguments[0]!)),
				["GetActiveUsersInGroupAsync"] = _ => Task.FromResult<IReadOnlyList<User>>([.. users.Values]),
				["GetGroupByIdAsync"] = arguments => Task.FromResult<Group?>(new Group
				{
					Id = (Guid)arguments[0]!,
					Name = "Operations",
					Metadata = new JsonObject
					{
						["slackChannelId"] = PrivacySeeds.SLACK_CHANNEL,
						["teamsChannelKey"] = PrivacySeeds.TEAMS_CHANNEL,
						["webhookConnection"] = CONNECTION,
						["note"] = PrivacySeeds.ALL,
					},
					IsActive = true,
					CreatedAt = DateTime.UnixEpoch,
					UpdatedAt = DateTime.UnixEpoch,
				}),
				["GetActiveAutomationRulesAsync"] = _ => Task.FromResult(rules),
			},
			out _);
	}

	/// <summary>A webhook connection whose address is seeded, and whose posts fail with the seeded values.</summary>
	internal sealed class SeededConnections(bool fail) : HttpMessageHandler, IConnectionSource, IConnectionHttpClientProvider
	{
		public System.Collections.Concurrent.ConcurrentQueue<string> Posted { get; } = [];

		public ValueTask<ConnectionDefinition?> GetAsync(string name, CancellationToken cancellationToken)
			=> ValueTask.FromResult<ConnectionDefinition?>(new ConnectionDefinition { Name = name, Type = "opsrotaplus-webhook", AllowedSteps = [] });

#pragma warning disable CA2000 // The provider owns the client, as the real one does.
		public ValueTask<HttpClient> GetClientAsync(string connectionName, string? stepName, CancellationToken cancellationToken)
			=> ValueTask.FromResult(new HttpClient(this, disposeHandler: false) { BaseAddress = new Uri(PrivacySeeds.URL) });
#pragma warning restore CA2000

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			if (fail)
			{
				throw PrivacySeeds.Failure();
			}

			Posted.Enqueue(await request.Content!.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
			return new HttpResponseMessage(HttpStatusCode.OK);
		}
	}

	private sealed class Resolver(IOpsRotaPlusDataOperations data, bool fail) : IOpsRotaPlusContactResolver
	{
		private readonly OpsRotaPlusContactResolver _inner = new(data);

		public Task<string?> ResolveUserAddressAsync(Guid userId, NotificationType channel, CancellationToken cancellationToken = default)
			=> fail && userId == BrokenUserId ? throw PrivacySeeds.Failure() : _inner.ResolveUserAddressAsync(userId, channel, cancellationToken);

		public Task<string?> ResolveGroupAddressAsync(Guid groupId, NotificationType channel, CancellationToken cancellationToken = default)
			=> _inner.ResolveGroupAddressAsync(groupId, channel, cancellationToken);
	}

	private sealed class Composer(bool fail) : IOpsRotaPlusMessageComposer
	{
		private readonly OpsRotaPlusMessageComposer _inner = new();

		public Task<AlertMessage> ComposeAsync(Alert alert, int level, Guid recipientUserId, NotificationType channel, AlertNotificationPurpose purpose, CancellationToken cancellationToken = default)
			=> fail && channel == NotificationType.MicrosoftTeams
				? throw PrivacySeeds.Failure()
				: _inner.ComposeAsync(alert, level, recipientUserId, channel, purpose, cancellationToken);
	}
}
