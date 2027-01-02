// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.Workflow.Engine;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.Container;

/// <summary>The container step as a host registers it.</summary>
internal sealed class ContainerStepsHost : IDisposable
{
	public const string IMAGE = "registry.example.com/team/tool:1.2";
	public const string SECRET = "s3cr-7e1a90b4c2";

	private readonly ServiceProvider _provider;
	private readonly string? _serviceKey;

	public ContainerStepsHost(Action<ContainerStepOptions>? configure = null, string? serviceKey = null, bool engine = false, FakeEngine? shared = null, string secret = SECRET, ContainerEngines? engines = null)
	{
		_serviceKey = serviceKey;
		Engine = shared ?? new FakeEngine();
		IConfiguration configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string?> { ["Keys:Token"] = secret })
			.Build();

		ServiceCollection services = [];
		_ = services.AddSingleton(configuration);
		_ = services.AddConnections(configuration);
		_ = services.AddSingleton<ILogger<ContainerSteps>>(Log);
		if (engines is not null)
		{
			_ = services.AddSingleton(engines);
		}
		else if (!engine)
		{
			_ = services.AddSingleton(new ContainerEngines { Open = _ => Engine });
		}

		_ = services.AddWorkflowWorker(builder => builder.AddContainerSteps(serviceKey));
		_ = services.Configure<ContainerStepOptions>(serviceKey ?? Microsoft.Extensions.Options.Options.DefaultName, options =>
		{
			ContainerImageOptions image = new() { Image = IMAGE };
			image.SecretEnvironment["API_TOKEN"] = "secret:config:Keys:Token";
			image.AllowRequestInput = true;
			options.AllowedImages.Add(image);
			configure?.Invoke(options);
		});
		_provider = services.BuildServiceProvider();
	}

	public FakeEngine Engine { get; }

	public RecordingLogger Log { get; } = new();

	public IServiceProvider Services => _provider;

	public IContainerSteps Steps => _provider.GetRequiredKeyedService<IContainerSteps>(_serviceKey);

	public static ContainerRunRequestV1 Request(string image = IMAGE, string key = "run-1") => new() { Image = image, Key = key };

	public Task<ContainerRunResultV1> RunAsync(ContainerRunRequestV1? request = null, CancellationToken? token = null, string instance = "test")
		=> Steps.RunV1Async(
			request ?? Request(),
			new StepRunContext { Instance = new WorkflowInstanceId { InstanceId = instance }, StepName = "Container/Run" },
			token ?? TestContext.Current.CancellationToken);

	public void Dispose() => _provider.Dispose();
}

/// <summary>Keeps what the step logs.</summary>
internal sealed class RecordingLogger : ILogger<ContainerSteps>
{
	public ConcurrentQueue<string> Entries { get; } = new();

	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		=> Entries.Enqueue($"{formatter(state, exception)} {exception}");
}
