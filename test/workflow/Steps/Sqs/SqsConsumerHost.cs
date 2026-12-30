// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

using GoldBull.Workflow.Steps.Sqs.Internal;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Sqs;

/// <summary>A consumer of one subscription, over the in-memory workflow store.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class SqsConsumerHost : IAsyncDisposable
{
	public const string SUBSCRIPTION = "orders";

	private readonly ServiceProvider _provider;

	private SqsConsumerHost(ServiceProvider provider) => _provider = provider;

	/// <summary>Gets what the consumer logged.</summary>
	public required RecordingLoggerFactory Log { get; init; }

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>Builds and starts the consumer. Without a <paramref name="sqs"/> the client library is used.</summary>
	/// <remarks>The queue is <c>orders-in</c> unless <paramref name="configure"/> names another one.</remarks>
	public static async Task<SqsConsumerHost> StartAsync(
		Action<SqsConsumerOptions>? configure = null,
		Dictionary<string, string?>? settings = null,
		FakeSqs? sqs = null,
		bool allowPlaintext = false,
		IWorkflowTriggerProcessor? processor = null,
		StoreOutage? outage = null,
		TimeProvider? time = null)
	{
		RecordingLoggerFactory log = new();
		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(settings ?? SqsStepsHost.Connection()).Build();
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(configuration);
		_ = services.AddSingleton<ILoggerFactory>(log).AddSingleton(typeof(ILogger<>), typeof(Logger<>));
		_ = services.AddConnections(configuration);
		_ = services.AddInMemoryWorkflowStore(static store => store.HubName = "default");
		_ = services.AddWorkflowClient();
		if (outage is not null)
		{
			_ = services.AddSingleton(provider => outage.Wrap(provider.GetRequiredService<WorkflowClient>()));
		}

		_ = services.AddSqsWorkflowConsumer(SUBSCRIPTION, options =>
		{
			options.Connection = SqsStepsHost.NAME;
			options.Queue = "orders-in";
			options.DeadLetterQueue = "orders-dead";
			options.Trigger.WorkflowName = "Orders";
			options.Trigger.Backoff.InitialDelay = TimeSpan.FromMilliseconds(10);
			options.Trigger.Backoff.MaxDelay = TimeSpan.FromMilliseconds(50);
			configure?.Invoke(options);
		});
		_ = services.Configure<SqsStepOptions>(options => options.AllowPlaintext = allowPlaintext);
		if (sqs is not null)
		{
			_ = services.Replace(ServiceDescriptor.Singleton(provider => new SqsConnector(provider.GetRequiredService<IConnectionSecrets>())
			{
				Connect = sqs.Connect,
			}));
		}

		if (time is not null)
		{
			_ = services.AddSingleton(time);
		}

		if (processor is not null)
		{
			_ = services.Replace(ServiceDescriptor.Singleton(processor));
		}

		SqsConsumerHost host = new(services.BuildServiceProvider()) { Log = log };
		try
		{
			foreach (IHostedService service in host._provider.GetServices<IHostedService>())
			{
				await service.StartAsync(Token).ConfigureAwait(true);
			}
		}
		catch
		{
			await host.DisposeAsync().ConfigureAwait(true);
			throw;
		}

		return host;
	}

	/// <summary>Stops the consumer, which leaves what it has not settled.</summary>
	public async Task StopAsync()
	{
		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StopAsync(Token).ConfigureAwait(true);
		}
	}

	/// <summary>Gets the instance that a message with this key starts, or <see langword="null"/>.</summary>
	public Task<WorkflowSnapshot?> InstanceAsync(string key)
		=> _provider.GetRequiredService<IWorkflowClient>().GetStateAsync(
			$"msg:{SUBSCRIPTION}:{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))}", cancellationToken: Token);

	/// <summary>Waits until a condition holds, and fails after 60 seconds.</summary>
	public static async Task UntilAsync(Func<Task<bool>> condition)
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
		limit.CancelAfter(TimeSpan.FromSeconds(60));
		while (!await condition().ConfigureAwait(true))
		{
			await Task.Delay(TimeSpan.FromMilliseconds(20), limit.Token).ConfigureAwait(true);
		}
	}

	/// <summary>Waits until a condition holds, and fails after 60 seconds.</summary>
	public static Task UntilAsync(Func<bool> condition) => UntilAsync(() => Task.FromResult(condition()));

	public async ValueTask DisposeAsync()
	{
		await StopAsync().ConfigureAwait(true);
		await _provider.DisposeAsync().ConfigureAwait(true);
		Log.Dispose();
	}
}
