// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Workflow.Escalation;
using GoldBull.Workflow;
using GoldBull.Workflow.Engine;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// One SLA target that applies to every group and severity, and a shorter one for critical alerts.
/// </summary>
internal sealed class SlaTable
{
	public SlaTable()
		=> Store = SingleMethodProxy.Create<IOpsRotaPlusSlaStore>("FindActiveAsync", arguments => Task.FromResult(Find((Guid)arguments[0]!, (AlertSeverity)arguments[1]!)));

	public IOpsRotaPlusSlaStore Store { get; }

	/// <summary>Gets or sets the minutes to resolve an alert, or <see langword="null"/> for no target.</summary>
	public int? Minutes { get; set; }

	/// <summary>Gets or sets the minutes for a critical alert, when they differ.</summary>
	public int? CriticalMinutes { get; set; }

	private SlaTarget? Find(Guid group, AlertSeverity severity)
		=> (severity == AlertSeverity.Critical ? CriticalMinutes ?? Minutes : Minutes) is { } minutes
			? new SlaTarget
			{
				Id = Guid.Empty,
				AssignmentGroupId = group,
				Severity = severity,
				ResolveMinutes = minutes,
				IsActive = true,
				CreatedAt = DateTime.UnixEpoch,
				UpdatedAt = DateTime.UnixEpoch,
			}
			: null;
}

/// <summary>
/// A host as an application builds it: the registered steps, workflow and alert service on the in-memory workflow store,
/// with a fake alert store and data operations and a clock the test moves.
/// </summary>
internal sealed class AlertServiceHost : IAsyncDisposable
{
	public static readonly Guid GroupId = Guid.Parse("00000000-0000-0000-0000-0000000000a0");
	public static readonly Guid OtherGroupId = Guid.Parse("00000000-0000-0000-0000-0000000000b0");
	public static readonly Guid FallbackId = Guid.Parse("00000000-0000-0000-0000-0000000000c0");
	public static readonly Guid UserId = Guid.Parse("00000000-0000-0000-0000-000000000001");
	public static readonly TimeSpan Delay = TimeSpan.FromMinutes(5);

	private readonly ServiceProvider _provider;
	private readonly CancellationTokenSource _limit;

	private AlertServiceHost(ServiceProvider provider, FakeAlertStore alerts, FakeProviders providers, OffsetTimeProvider clock, CancellationTokenSource limit)
	{
		_provider = provider;
		_limit = limit;
		Alerts = alerts;
		Providers = providers;
		Clock = clock;
	}

	public FakeAlertStore Alerts { get; }

	public FakeProviders Providers { get; }

	public OffsetTimeProvider Clock { get; }

	/// <summary>Gets the SLA table of the host.</summary>
	public SlaTable Sla { get; private init; } = new();

	public CancellationToken Token => _limit.Token;

	public IWorkflowClient Client => _provider.GetRequiredService<IWorkflowClient>();

	public IOpsRotaPlusAlertService Service => _provider.GetRequiredService<IOpsRotaPlusAlertService>();

	public static async Task<AlertServiceHost> StartAsync(
		bool withPolicy = true,
		Action<OpsRotaPlusStepsOptions>? configure = null,
		int? resolveMinutes = null,
		IOpsRotaPlusAlertDeadlineSource? source = null)
	{
		CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(60));
		OffsetTimeProvider clock = new();
		FakeAlertStore alerts = new() { Clock = clock };
		SlaTable sla = new() { Minutes = resolveMinutes };
		FakeProviders providers = new();
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(clock);
		services.AddSingleton(alerts.Store);
		services.AddSingleton(sla.Store);

		if (source is not null)
		{
			services.AddSingleton(source);
		}
		services.AddSingleton(Data(withPolicy));
		services.AddSingleton<IOpsRotaPlusEmailNotificationService>(providers);
		services.AddInMemoryWorkflowStore(static options => options.HubName = "default");
		services.AddWorkflowWorker(builder => builder
			.AddOpsRotaPlusSteps(options =>
			{
				options.FallbackGroupId = FallbackId;
				options.FallbackChannels.Add(NotificationType.Email);
				configure?.Invoke(options);
			})
			.AddOpsRotaPlusEscalationWorkflow());
		services.AddWorkflowClient();
		services.AddOpsRotaPlusAlertService();

		AlertServiceHost host = new(services.BuildServiceProvider(), alerts, providers, clock, limit) { Sla = sla };
		WorkflowWorker worker = host._provider.GetRequiredService<WorkflowWorker>();
		host._provider.GetRequiredService<Microsoft.Extensions.Options.IStartupValidator>().Validate();
		await worker.StartAsync(limit.Token).ConfigureAwait(false);
		return host;
	}

	/// <summary>Stops the worker, as when its process ends. <paramref name="whileStopping"/> runs before the stop is awaited.</summary>
	public async Task StopWorkerAsync(Action? whileStopping = null)
	{
		Task stopped = _provider.GetRequiredService<WorkflowWorker>().StopAsync(forced: true, Token);
		whileStopping?.Invoke();
		await stopped.ConfigureAwait(false);
	}

	public Task StartWorkerAsync() => _provider.GetRequiredService<WorkflowWorker>().StartAsync(Token);

	public static AlertOpenRequest Report(AlertSeverity? severity = null)
		=> new() { AssignmentGroupId = GroupId, DedupKey = "disk-full", Data = new JsonObject { ["host"] = "db-1" }, Severity = severity };

	public static string Instance(Alert alert, int runNumber) => EscalationNames.InstanceId(alert.Id, runNumber);

	public Task<WorkflowSnapshot?> StateAsync(Alert alert, int runNumber)
		=> Client.GetStateAsync(Instance(alert, runNumber), executionId: null, Token);

	public async Task<EscalationResultV1> ResultAsync(Alert alert, int runNumber)
	{
		WorkflowSnapshot? started = await StateAsync(alert, runNumber).ConfigureAwait(false);
		Assert.NotNull(started);
		WorkflowSnapshot? state = await Client
			.WaitForCompletionAsync(Instance(alert, runNumber), started.Instance.ExecutionId, TimeSpan.FromSeconds(20), Token)
			.ConfigureAwait(false);

		Assert.NotNull(state);
		Assert.True(state.Status == WorkflowStatus.Completed, $"Run {runNumber} ended {state.Status}.");
		return (EscalationResultV1)JsonPayloadSerializer.Default.Deserialize(state.Output, typeof(EscalationResultV1))!;
	}

	public async Task WaitForAsync(Func<Task<bool>> condition, string what)
	{
		long started = TimeProvider.System.GetTimestamp();

		while (!await condition().ConfigureAwait(false))
		{
			Assert.True(TimeProvider.System.GetElapsedTime(started) < TimeSpan.FromSeconds(20), $"Timed out waiting for {what}.");
			await Task.Delay(TimeSpan.FromMilliseconds(20), Token).ConfigureAwait(false);
		}
	}

	public async ValueTask DisposeAsync()
	{
		await _provider.GetRequiredService<WorkflowWorker>().StopAsync(forced: true, CancellationToken.None).ConfigureAwait(false);
		await _provider.DisposeAsync().ConfigureAwait(false);
		_limit.Dispose();
	}

	// The first group has one level for one user, or none at all; the other group always has one.
	internal static IOpsRotaPlusDataOperations Data(bool withPolicy, IReadOnlySet<Guid>? assignmentGroups = null)
	{
		EscalationMatrix Level(Guid group) => new()
		{
			Id = group,
			AssignmentGroupId = group,
			Level = 1,
			DelaySeconds = (int)Delay.TotalSeconds,
			Action = EscalationAction.Notify,
			TargetUserId = UserId,
			NotificationType = NotificationType.Email,
			Conditions = new JsonObject(),
			IsActive = true,
			CreatedAt = DateTime.UnixEpoch,
			UpdatedAt = DateTime.UnixEpoch,
		};
		User user = new()
		{
			Id = UserId,
			UserId = "on-call",
			Email = "person@example.com",
			Metadata = new JsonObject(),
			IsActive = true,
			CreatedAt = DateTime.UnixEpoch,
			UpdatedAt = DateTime.UnixEpoch,
		};

		return ScriptedProxy.Create<IOpsRotaPlusDataOperations>(
			new Dictionary<string, Func<object?[], object?>>
			{
				["GetEscalationMatricesByAssignmentGroupIdAsync"] = arguments => Task.FromResult<IReadOnlyList<EscalationMatrix>>(
					(Guid)arguments[0]! == OtherGroupId || withPolicy ? [Level((Guid)arguments[0]!)] : []),
				["GetEscalationMatrixByIdAsync"] = arguments => Task.FromResult<EscalationMatrix?>(Level((Guid)arguments[0]!)),
				["GetUserByIdAsync"] = _ => Task.FromResult<User?>(user),
				["GetActiveUsersInGroupAsync"] = _ => Task.FromResult<IReadOnlyList<User>>([user]),
				["GetActiveAutomationRulesAsync"] = _ => Task.FromResult<IReadOnlyList<AutomationRule>>([]),
				["GetAssignmentGroupByIdAsync"] = arguments => Task.FromResult(assignmentGroups?.Contains((Guid)arguments[0]!) == false
					? null
					: new AssignmentGroup
					{
						Id = (Guid)arguments[0]!,
						GroupId = "group",
						GroupName = "Group",
						Metadata = new JsonObject(),
						IsActive = true,
						LastRrIndex = 0,
						CreatedAt = DateTime.UnixEpoch,
						UpdatedAt = DateTime.UnixEpoch,
					}),
			},
			out _);
	}
}
