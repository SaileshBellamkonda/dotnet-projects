// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.Workflow.Store;

using Microsoft.Extensions.Configuration;

using static GoldBull.Workflow.Steps.Rest.RestStepsServer;

namespace GoldBull.Workflow.Steps.Rest.Published;

// A store with every facet the published connectors and the worker use, so one proxy can stand in front of the in-memory store.
internal interface IPublishingTestStore : IWorkflowStore, IWorkflowConnectorPublishingStore, IWorkflowWorkerRegistry;

/// <summary>Forwards every call to the in-memory store, except a connector read the test answers itself.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Created by DispatchProxy.")]
[SuppressMessage("Performance", "CA1852", Justification = "DispatchProxy derives from it at run time.")]
internal class FaultingStore : DispatchProxy
{
	private IWorkflowStore _inner = null!;

	/// <summary>Answers a connector read: a result to give instead, a throw, or <see langword="null"/> to forward it.</summary>
	public Func<string, int, string?, Task<WorkflowConnectorVersion?>?>? Read { get; set; }

	/// <summary>The hash of each connector read, in order.</summary>
	public ConcurrentQueue<string?> Reads { get; } = new();

	public static (IPublishingTestStore Store, FaultingStore Control) Around(IWorkflowStore inner)
	{
		IPublishingTestStore store = Create<IPublishingTestStore, FaultingStore>();
		FaultingStore control = (FaultingStore)(object)store;
		control._inner = inner;
		return (store, control);
	}

	/// <summary>A store that offers the worker nothing but <see cref="IWorkflowStore"/>.</summary>
	public static IWorkflowStore WithoutFacets(IWorkflowStore inner)
	{
		IWorkflowStore store = Create<IWorkflowStore, FaultingStore>();
		((FaultingStore)(object)store)._inner = inner;
		return store;
	}

	protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
	{
		if (targetMethod!.Name == nameof(IWorkflowConnectorStore.GetConnectorAsync))
		{
			Reads.Enqueue((string?)args![2]);
			if (Read?.Invoke((string)args[0]!, (int)args[1]!, (string?)args[2]) is { } answer)
			{
				return answer;
			}
		}

		return targetMethod.Invoke(_inner, BindingFlags.DoNotWrapExceptions, binder: null, args, culture: null);
	}
}

/// <summary>A host with the in-memory store, a server on the loopback address and workers that run published connectors.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "UPPER_SNAKE_CASE is the repository's constant style.")]
internal sealed class PublishedHost : IDisposable
{
	public const string CONNECTOR = "crm";
	public const string STEP = "RestPublished/crm/get";

	private readonly List<ServiceProvider> _providers = [];
	private readonly ConcurrentDictionary<string, IWorkflowStore> _stores = new(StringComparer.Ordinal);
	private readonly CancellationTokenSource _limit;

	public PublishedHost()
	{
		_limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		_limit.CancelAfter(TimeSpan.FromSeconds(90));
	}

	public RestStepsServer Server { get; } = new() { Respond = static _ => Answer("""{"id":1}""", "200 OK") };

	public ConcurrentQueue<string> Log { get; } = new();

	public CancellationToken Token => _limit.Token;

	/// <summary>The store of a hub, shared by every provider the host starts.</summary>
	public IWorkflowStore Store(string hub = "default")
		=> _stores.GetOrAdd(hub, static name => new ServiceCollection()
			.AddInMemoryWorkflowStore(options => options.HubName = name)
			.BuildServiceProvider()
			.GetRequiredService<IWorkflowStore>());

	/// <summary>The settings of one <c>http</c> connection to the server, with both limits.</summary>
	public Dictionary<string, string?> Connection(string name, params string[] allowedSteps)
	{
		string root = "Connections:" + name + ":";
		Dictionary<string, string?> settings = new()
		{
			[root + "Type"] = "http",
			[root + "BaseAddress"] = Server.Address,
			[root + "Network:AllowLoopback"] = "true",
			[root + "Retry:MaxRetries"] = "0",
			[root + "Limits:AllowedMethods:0"] = "GET",
			[root + "Limits:AllowedPathPrefixes:0"] = "v1",
		};
		for (int index = 0; index < allowedSteps.Length; index++)
		{
			settings[string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{root}AllowedSteps:{index}")] = allowedSteps[index];
		}

		return settings;
	}

	public async Task<ServiceProvider> StartAsync(Dictionary<string, string?> connections, Action<IServiceCollection> configure)
	{
		ServiceCollection services = new();
		services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(new Lines(Log)));
		services.AddConnections(new ConfigurationBuilder().AddInMemoryCollection(connections).Build());
		configure(services);
		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		foreach (IHostedService hosted in provider.GetServices<IHostedService>())
		{
			if (hosted is IHostedLifecycleService lifecycle)
			{
				await lifecycle.StartingAsync(Token).ConfigureAwait(false);
			}
		}

		foreach (IHostedService hosted in provider.GetServices<IHostedService>())
		{
			await hosted.StartAsync(Token).ConfigureAwait(false);
		}

		return provider;
	}

	/// <summary>One unkeyed worker with the opt-in over the given store.</summary>
	public Task<ServiceProvider> StartWorkerAsync(Dictionary<string, string?> connections, IWorkflowStore? store = null, Action<IServiceCollection>? configure = null)
		=> StartAsync(connections, services =>
		{
			services.AddSingleton(store ?? Store());
			configure?.Invoke(services);
			services.AddWorkflowWorker(
				builder => builder.AddRestPublishedConnectors().AddAnnotatedWorkflowsFrom(typeof(CallPublished)),
				configureOptions: Fast);
			services.AddWorkflowClient();
		});

	// Redelivery at once: the delay of an abandoned item is counted in whole seconds, so a shorter one is none.
	public static void Fast(WorkflowWorkerOptions options)
	{
		options.RetryDelayBase = TimeSpan.FromMilliseconds(1);
		options.RetryDelayMax = TimeSpan.FromMilliseconds(1);
	}

	public async Task PublishAsync(string document, string name = CONNECTOR, int version = 1, string hub = "default")
		=> await ((IWorkflowConnectorPublishingStore)Store(hub)).PublishConnectorAsync(
			new WorkflowConnectorPublication
			{
				Name = name,
				Version = version,
				Document = document,
				StepCount = 1,
				SchemaBytes = 0,
				MaxActiveSteps = 1000,
				MaxActiveSchemaBytes = 1024 * 1024,
			},
			"test",
			Token).ConfigureAwait(false);

	public Task SetStatusAsync(WorkflowConnectorStatus status, string name = CONNECTOR, int version = 1)
		=> ((IWorkflowConnectorPublishingStore)Store()).SetConnectorStatusAsync(name, version, status, "test", Token);

	/// <summary>A connector with a GET operation <c>get</c> and, on request, further ones like it.</summary>
	public static string Document(string name = CONNECTOR, int version = 1, string path = "v1/items", params string[] operations)
	{
		JsonObject all = [];
		foreach (string operation in operations is { Length: > 0 } ? operations : ["get"])
		{
			all[operation] = new JsonObject { ["label"] = "Get items", ["method"] = "GET", ["path"] = path };
		}

		return new JsonObject { ["format"] = 1, ["name"] = name, ["version"] = version, ["connectionType"] = "http", ["operations"] = all }.ToJsonString();
	}

	/// <summary>Runs a workflow that schedules one step by name, and gives its final state and history.</summary>
	public async Task<(WorkflowSnapshot State, IReadOnlyList<WorkflowHistoryEnvelope> History)> CallAsync(
		ServiceProvider provider, string step = STEP, string version = "V1", string connection = CONNECTOR, string? serviceKey = null, int calls = 1)
	{
		WorkflowClient client = serviceKey is null ? provider.GetRequiredService<WorkflowClient>() : provider.GetRequiredKeyedService<WorkflowClient>(serviceKey);
		IWorkflowStore store = serviceKey is null ? provider.GetRequiredService<IWorkflowStore>() : provider.GetRequiredKeyedService<IWorkflowStore>(serviceKey);
		WorkflowInstanceId started = await client.StartWorkflowAsync(
			"Rest/CallPublished", "V1", new CallPublished.Input { Step = step, Version = version, Connection = connection, Calls = calls }, Token).ConfigureAwait(false);
		return await FinishedAsync(client, store, started).ConfigureAwait(false);
	}

	public async Task<(WorkflowSnapshot State, IReadOnlyList<WorkflowHistoryEnvelope> History)> FinishedAsync(
		WorkflowClient client, IWorkflowStore store, WorkflowInstanceId started)
	{
		WorkflowSnapshot state = (await client.WaitForCompletionAsync(started.InstanceId, executionId: null, TimeSpan.FromSeconds(60), Token).ConfigureAwait(false))!;
		return (state, await store.GetHistoryEventsAsync(started.InstanceId, started.ExecutionId!, Token).ConfigureAwait(false));
	}

	public void Dispose() => StopAsync().GetAwaiter().GetResult();

	private async Task StopAsync()
	{
		foreach (ServiceProvider provider in _providers)
		{
			foreach (IHostedService hosted in provider.GetServices<IHostedService>())
			{
				await hosted.StopAsync(CancellationToken.None).ConfigureAwait(false);
			}

			await provider.DisposeAsync().ConfigureAwait(false);
		}

		Server.Dispose();
		_limit.Dispose();
	}

	private sealed class Lines(ConcurrentQueue<string> lines) : ILoggerProvider, ILogger
	{
		public ILogger CreateLogger(string categoryName) => this;

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> lines.Enqueue($"{formatter(state, exception)} {exception}");

		public void Dispose()
		{
		}
	}
}

/// <summary>Schedules the step named in its input, as workflow code calls a published operation.</summary>
[Workflow(Name = "Rest/CallPublished", Version = "V1")]
[SuppressMessage("Performance", "CA1812", Justification = "Found by reflection over its attribute.")]
internal sealed class CallPublished : WorkflowBase<CallPublished.Input, CallPublished.Result>
{
	protected override async Task<Result> ExecuteAsync(WorkflowRunContext context, Input input)
	{
		JsonElement answer = default;
		for (int call = 0; call < Math.Max(input.Calls, 1); call++)
		{
			answer = await context.ScheduleStep<JsonElement>(input.Step, input.Version, input.Connection, new Dictionary<string, object>()).ConfigureAwait(true);
		}

		return new Result { Answer = answer };
	}

	internal sealed record Input : BaseInput
	{
		public required string Step { get; init; }

		public required string Version { get; init; }

		public required string Connection { get; init; }

		public int Calls { get; init; }
	}

	internal sealed record Result : BaseResult
	{
		public JsonElement Answer { get; init; }
	}
}
