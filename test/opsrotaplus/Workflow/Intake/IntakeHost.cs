// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Alerts;
using GoldBull.OpsRotaPlus.Workflow.Escalation;
using GoldBull.Workflow;
using GoldBull.Workflow.Engine;
using GoldBull.Workflow.Store;

using Microsoft.Extensions.Logging;

namespace GoldBull.OpsRotaPlus.Workflow.Intake;

/// <summary>Keeps every log line, with the exception that came with it.</summary>
internal sealed class CapturedLogs : ILoggerProvider
{
	public ConcurrentQueue<string> Lines { get; } = [];

	public ILogger CreateLogger(string categoryName) => new Logger(Lines);

	public void Dispose()
	{
	}

	private sealed class Logger(ConcurrentQueue<string> lines) : ILogger
	{
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> lines.Enqueue($"{formatter(state, exception)} {exception}");
	}
}

/// <summary>
/// A host with the intake, the escalation and the alert service as an application registers them, on the in-memory
/// workflow store, with a fake alert store.
/// </summary>
internal sealed class IntakeHost : IAsyncDisposable
{
	public static readonly Guid GroupId = AlertServiceHost.GroupId;
	public static readonly Guid FallbackId = AlertServiceHost.FallbackId;

	// Not the fallback group: alerts belong to assignment groups, the fallback is a group of users.
	public static readonly Guid FailureGroupId = Guid.Parse("00000000-0000-0000-0000-0000000000f0");

	private readonly ServiceProvider _provider;
	private readonly CancellationTokenSource _limit;
	private readonly OffsetTimeProvider _clock;

	private IntakeHost(ServiceProvider provider, FakeAlertStore alerts, CapturedLogs logs, OffsetTimeProvider clock, CancellationTokenSource limit)
	{
		_provider = provider;
		_clock = clock;
		_limit = limit;
		Alerts = alerts;
		Logs = logs;
	}

	public FakeAlertStore Alerts { get; }

	public CapturedLogs Logs { get; }

	public FakeProviders Providers => (FakeProviders)_provider.GetRequiredService<IOpsRotaPlusEmailNotificationService>();

	public CancellationToken Token => _limit.Token;

	public IOpsRotaPlusIntakeSteps Steps => _provider.GetRequiredService<IOpsRotaPlusIntakeSteps>();

	private IWorkflowClient Client => _provider.GetRequiredService<IWorkflowClient>();

	public static AlertSourceOptions Source(Guid? group)
		=> new() { Format = AlertFormat.Alertmanager, DefaultAssignmentGroup = group, TicketLabel = "ticket" };

	public static async Task<IntakeHost> StartAsync(
		Action<OpsRotaPlusStepsOptions>? steps = null,
		Action<OpsRotaPlusIntakeOptions>? intake = null,
		bool fallback = true,
		bool worker = true,
		Action<IServiceCollection, IWorkflowWorkerBuilder>? more = null)
	{
		CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(60));
		OffsetTimeProvider clock = new();
		FakeAlertStore alerts = new() { Clock = clock, AssignmentGroups = new HashSet<Guid> { GroupId, FailureGroupId } };
		CapturedLogs logs = new();
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(clock);
		services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
		services.AddSingleton(alerts.Store);
		services.AddSingleton(alerts.Intake);
		services.AddSingleton(new SlaTable().Store);
		services.AddSingleton(AlertServiceHost.Data(withPolicy: true, alerts.AssignmentGroups));
		services.AddSingleton<IOpsRotaPlusEmailNotificationService>(new FakeProviders());
		services.AddInMemoryWorkflowStore(static options => options.HubName = "default");
		services.AddWorkflowWorker(builder => builder
			.AddOpsRotaPlusSteps(options =>
			{
				if (fallback)
				{
					options.FallbackGroupId = FallbackId;
					options.FallbackChannels.Add(NotificationType.Email);
				}
				else
				{
					options.AllowNoFallbackGroup = true;
				}

				steps?.Invoke(options);
			})
			.AddOpsRotaPlusEscalationWorkflow()
			.AddOpsRotaPlusAlertIntake(options =>
			{
				options.Sources[Deliveries.HOOK] = Source(GroupId);
				options.FailureAssignmentGroupId = fallback ? FailureGroupId : null;
				intake?.Invoke(options);
			}));
		services.AddWorkflowWorker(builder => more?.Invoke(services, builder));
		services.AddWorkflowClient();

		IntakeHost host = new(services.BuildServiceProvider(), alerts, logs, clock, limit);

		if (worker)
		{
			await host._provider.GetRequiredService<WorkflowWorker>().StartAsync(limit.Token).ConfigureAwait(false);
		}

		return host;
	}

	public void Advance(TimeSpan time) => _clock.Advance(time);

	/// <summary>Gets the escalation run of an alert, or <see langword="null"/> when none was started.</summary>
	public Task<WorkflowSnapshot?> EscalationRunAsync(Alert alert)
		=> Client.GetStateAsync(EscalationNames.InstanceId(alert.Id, alert.RunNumber), executionId: null, Token);

	/// <summary>Moves the clock to noon of the next day, so that no test runs over a midnight by chance.</summary>
	/// <returns>That day, as a key writes it.</returns>
	public string AdvanceToNoon()
	{
		_clock.Advance(TimeSpan.FromHours(36) - _clock.GetUtcNow().TimeOfDay);
		return _clock.GetUtcNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
	}

	/// <summary>Reads and applies a delivery with the two steps, as the workflow does.</summary>
	public async Task<ApplyAlertResultV1> DeliverAsync(JsonNode body, string hook = Deliveries.HOOK)
	{
		ParseAlertResultV1 parsed = await Steps.ParseAlertAsync(new ParseAlertRequestV1(hook, body), Token).ConfigureAwait(false);
		return await Steps.ApplyAlertAsync(new ApplyAlertRequestV1(hook, parsed.Routes), Token).ConfigureAwait(false);
	}

	/// <summary>Runs the intake workflow to its end, past its retry waits.</summary>
	public async Task<WorkflowSnapshot> RunAsync(JsonNode body, string hook = Deliveries.HOOK, string instanceId = "intake-1")
	{
		WorkflowWebhookEvent input = new(hook, "delivery-1", null, DateTimeOffset.UtcNow, body, new Dictionary<string, string>());
		WorkflowInstanceId started = await Client
			.StartWorkflowAsync(instanceId, IntakeNames.INTAKE_WORKFLOW, IntakeNames.VERSION, input, Token)
			.ConfigureAwait(false);
		long from = TimeProvider.System.GetTimestamp();

		while (true)
		{
			WorkflowSnapshot? state = await Client.GetStateAsync(instanceId, started.ExecutionId, Token).ConfigureAwait(false);

			if (state is { Status: not (WorkflowStatus.Pending or WorkflowStatus.Running) })
			{
				return state;
			}

			Assert.True(TimeProvider.System.GetElapsedTime(from) < TimeSpan.FromSeconds(30), "Timed out waiting for the intake to end.");
			_clock.Advance(TimeSpan.FromSeconds(30));
			await Task.Delay(TimeSpan.FromMilliseconds(100), Token).ConfigureAwait(false);
		}
	}

	/// <summary>Gets what history recorded for a run, as JSON.</summary>
	public async Task<IReadOnlyList<string>> HistoryAsync(string instanceId)
	{
		WorkflowSnapshot? run = await Client.GetStateAsync(instanceId, executionId: null, Token).ConfigureAwait(false);
		return await HistoryAsync(run!).ConfigureAwait(false);
	}

	/// <summary>Gets what history recorded for an intake run, as JSON.</summary>
	public async Task<IReadOnlyList<string>> HistoryAsync(WorkflowSnapshot run)
	{
		IReadOnlyList<WorkflowHistoryEnvelope> history = await _provider.GetRequiredService<IWorkflowStore>()
			.GetHistoryEventsAsync(run.Instance.InstanceId, run.Instance.ExecutionId!, Token)
			.ConfigureAwait(false);

		return [.. history.Select(entry => entry.Payload)];
	}

	public async ValueTask DisposeAsync()
	{
		await _provider.GetRequiredService<WorkflowWorker>().StopAsync(forced: true, CancellationToken.None).ConfigureAwait(false);
		await _provider.DisposeAsync().ConfigureAwait(false);
		_limit.Dispose();
	}
}
