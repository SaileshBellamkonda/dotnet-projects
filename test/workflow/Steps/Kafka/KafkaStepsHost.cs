// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Kafka.Internal;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>A host with the steps, the real connection services and a connection named <see cref="NAME"/>.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class KafkaStepsHost
{
	public const string NAME = "events";

	public const string PASSWORD = "zq9+shared/password=";

	/// <summary>A connection with SASL over TLS, whose password is <see cref="PASSWORD"/>.</summary>
	public static Dictionary<string, string?> Connection(string password = PASSWORD) => new()
	{
		[$"Connections:{NAME}:Type"] = "kafka",
		[$"Connections:{NAME}:BootstrapServers"] = "broker.example.test:9093",
		[$"Connections:{NAME}:SecurityProtocol"] = "SaslSsl",
		[$"Connections:{NAME}:SaslMechanism"] = "SCRAM-SHA-512",
		[$"Connections:{NAME}:User"] = "producer",
		[$"Connections:{NAME}:Password"] = password,
	};

	/// <summary>A connection to a broker without TLS and without a password.</summary>
	public static Dictionary<string, string?> Plaintext(string bootstrapServers) => new()
	{
		[$"Connections:{NAME}:Type"] = "kafka",
		[$"Connections:{NAME}:BootstrapServers"] = bootstrapServers,
		[$"Connections:{NAME}:SecurityProtocol"] = "Plaintext",
	};

	/// <summary>Builds the services. Without a <paramref name="kafka"/> the client library is used.</summary>
	public static ServiceProvider Services(
		FakeKafka? kafka,
		Action<KafkaStepOptions>? options = null,
		Dictionary<string, string?>? settings = null,
		ILoggerFactory? log = null)
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(settings ?? Connection()).Build();
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(configuration);
		_ = services.AddConnections(configuration);
		_ = services.AddWorkflowWorker(static builder => builder.AddKafkaSteps());
		if (log is not null)
		{
			_ = services.Replace(ServiceDescriptor.Singleton(log)).AddSingleton(typeof(ILogger<>), typeof(Logger<>));
		}

		if (options is not null)
		{
			_ = services.Configure(Microsoft.Extensions.Options.Options.DefaultName, options);
		}

		if (kafka is not null)
		{
			_ = services.Replace(ServiceDescriptor.Singleton(provider => new KafkaConnector(provider.GetRequiredService<IConnectionSecrets>())
			{
				Connect = kafka.ConnectAsync,
			}));
		}

		return services.BuildServiceProvider();
	}

	/// <summary>Produces the way the engine calls the step.</summary>
	public static Task<KafkaProduceResultV1> ProduceAsync(this IServiceProvider provider, KafkaProduceRequestV1 request)
		=> provider.GetRequiredService<IKafkaSteps>().ProduceV1Async(
			request,
			new() { Instance = new WorkflowInstanceId { InstanceId = "test" }, StepName = "Kafka/Produce" },
			TestContext.Current.CancellationToken);
}
