// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Azure.Core;

using GoldBull.Workflow.Steps.ServiceBus.Internal;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.ServiceBus;

/// <summary>A host with the steps, the real connection services and a connection named <see cref="NAME"/>.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class ServiceBusStepsHost
{
	public const string NAME = "bus";

	public const string KEY = "zq9+shared/access=";

	public const string CONNECTION_STRING = $"Endpoint=sb://bus.example.test/;SharedAccessKeyName=send;SharedAccessKey={KEY}";

	public static Dictionary<string, string?> Connection(string connectionString = CONNECTION_STRING) => new()
	{
		[$"Connections:{NAME}:Type"] = "servicebus",
		[$"Connections:{NAME}:ConnectionString"] = connectionString,
	};

	/// <summary>Builds the services. Without a <paramref name="bus"/> the client library is used.</summary>
	public static ServiceProvider Services(
		FakeServiceBus? bus,
		Action<ServiceBusStepOptions>? options = null,
		Dictionary<string, string?>? settings = null,
		ILoggerFactory? log = null,
		Action<IServiceCollection>? register = null)
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(settings ?? Connection()).Build();
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(configuration);
		_ = services.AddConnections(configuration);
		_ = services.AddWorkflowWorker(static builder => builder.AddServiceBusSteps());
		if (log is not null)
		{
			_ = services.Replace(ServiceDescriptor.Singleton(log)).AddSingleton(typeof(ILogger<>), typeof(Logger<>));
		}

		if (options is not null)
		{
			_ = services.Configure(Microsoft.Extensions.Options.Options.DefaultName, options);
		}

		if (bus is not null)
		{
			_ = services.Replace(ServiceDescriptor.Singleton(provider => new ServiceBusConnector(
				provider.GetRequiredService<IConnectionSecrets>(), name => provider.GetKeyedService<TokenCredential>(name))
			{
				Connect = bus.ConnectAsync,
			}));
		}

		register?.Invoke(services);
		return services.BuildServiceProvider();
	}

	/// <summary>Sends the way the engine calls the step.</summary>
	public static Task<ServiceBusSendResultV1> SendAsync(this IServiceProvider provider, ServiceBusSendRequestV1 request)
		=> provider.GetRequiredService<IServiceBusSteps>().SendV1Async(
			request,
			new() { Instance = new WorkflowInstanceId { InstanceId = "test" }, StepName = "ServiceBus/Send" },
			TestContext.Current.CancellationToken);
}
