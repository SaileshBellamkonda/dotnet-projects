// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.RabbitMq.Internal;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.RabbitMq;

/// <summary>A host with the steps, the real connection services and a connection named <see cref="NAME"/>.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class RabbitMqStepsHost
{
	public const string NAME = "broker";

	public const string PASSWORD = "zq9 rabbit secret";

	/// <summary>The configuration of the connection, with some settings replaced or, with a <see langword="null"/> value, removed.</summary>
	public static Dictionary<string, string?> Connection(params (string Key, string? Value)[] changes)
	{
		Dictionary<string, string?> settings = new()
		{
			[$"Connections:{NAME}:Type"] = "rabbitmq",
			[$"Connections:{NAME}:Host"] = "rabbit.example.test",
			[$"Connections:{NAME}:Auth:UserName"] = "alice",
			[$"Connections:{NAME}:Auth:Password"] = PASSWORD,
		};

		foreach ((string key, string? value) in changes)
		{
			if (value is null)
			{
				_ = settings.Remove($"Connections:{NAME}:{key}");
			}
			else
			{
				settings[$"Connections:{NAME}:{key}"] = value;
			}
		}

		return settings;
	}

	/// <summary>Builds the services. Without a <paramref name="broker"/> the client library is used.</summary>
	public static ServiceProvider Services(
		FakeRabbitMqBroker? broker,
		Action<RabbitMqStepOptions>? options = null,
		Dictionary<string, string?>? settings = null,
		ILoggerFactory? log = null)
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(settings ?? Connection()).Build();
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(configuration);
		_ = services.AddConnections(configuration);
		_ = services.AddWorkflowWorker(static builder => builder.AddRabbitMqSteps());
		if (log is not null)
		{
			_ = services.Replace(ServiceDescriptor.Singleton(log)).AddSingleton(typeof(ILogger<>), typeof(Logger<>));
		}

		if (options is not null)
		{
			_ = services.Configure(Microsoft.Extensions.Options.Options.DefaultName, options);
		}

		if (broker is not null)
		{
			_ = services.Replace(ServiceDescriptor.Singleton(provider => new RabbitMqConnector(provider.GetRequiredService<IConnectionSecrets>())
			{
				Connect = broker.ConnectAsync,
			}));
		}

		return services.BuildServiceProvider();
	}

	/// <summary>The context the engine gives a step of this name.</summary>
	public static StepRunContext Context(string stepName = "RabbitMq/Publish")
		=> new() { Instance = new WorkflowInstanceId { InstanceId = "test" }, StepName = stepName };

	/// <summary>Publishes the way the engine calls the step.</summary>
	public static Task<RabbitMqPublishResultV1> PublishAsync(this IServiceProvider provider, RabbitMqPublishRequestV1 request)
		=> provider.GetRequiredService<IRabbitMqSteps>().PublishV1Async(request, Context(), TestContext.Current.CancellationToken);
}
