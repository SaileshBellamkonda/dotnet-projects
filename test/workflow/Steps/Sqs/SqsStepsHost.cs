// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Sqs.Internal;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Sqs;

/// <summary>A host with the steps, the real connection services and a connection named <see cref="NAME"/>.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class SqsStepsHost
{
	public const string NAME = "events";

	public const string ACCESS_KEY = "AKIAZQ9EXAMPLEKEY";

	public const string SECRET_KEY = "zq9+shared/secretkey=";

	/// <summary>A connection of a region with the keys <see cref="ACCESS_KEY"/> and <see cref="SECRET_KEY"/>.</summary>
	public static Dictionary<string, string?> Connection(string secretKey = SECRET_KEY) => new()
	{
		[$"Connections:{NAME}:Type"] = "sqs",
		[$"Connections:{NAME}:Region"] = "eu-west-1",
		[$"Connections:{NAME}:Auth:AccessKeyId"] = ACCESS_KEY,
		[$"Connections:{NAME}:Auth:SecretAccessKey"] = secretKey,
	};

	/// <summary>A connection to an SQS compatible service at an address.</summary>
	public static Dictionary<string, string?> At(string serviceUrl) => new()
	{
		[$"Connections:{NAME}:Type"] = "sqs",
		[$"Connections:{NAME}:ServiceUrl"] = serviceUrl,
		[$"Connections:{NAME}:Region"] = "elasticmq",
		[$"Connections:{NAME}:Auth:AccessKeyId"] = ACCESS_KEY,
		[$"Connections:{NAME}:Auth:SecretAccessKey"] = SECRET_KEY,
	};

	/// <summary>Builds the services. Without an <paramref name="sqs"/> the AWS SDK is used.</summary>
	public static ServiceProvider Services(
		FakeSqs? sqs,
		Action<SqsStepOptions>? options = null,
		Dictionary<string, string?>? settings = null,
		ILoggerFactory? log = null)
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(settings ?? Connection()).Build();
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(configuration);
		_ = services.AddConnections(configuration);
		_ = services.AddWorkflowWorker(static builder => builder.AddSqsSteps());
		if (log is not null)
		{
			_ = services.Replace(ServiceDescriptor.Singleton(log)).AddSingleton(typeof(ILogger<>), typeof(Logger<>));
		}

		if (options is not null)
		{
			_ = services.Configure(Microsoft.Extensions.Options.Options.DefaultName, options);
		}

		if (sqs is not null)
		{
			_ = services.Replace(ServiceDescriptor.Singleton(provider => new SqsConnector(provider.GetRequiredService<IConnectionSecrets>())
			{
				Connect = sqs.Connect,
			}));
		}

		return services.BuildServiceProvider();
	}

	/// <summary>Sends the way the engine calls the step.</summary>
	public static Task<SqsSendResultV1> SendAsync(this IServiceProvider provider, SqsSendRequestV1 request)
		=> provider.GetRequiredService<ISqsSteps>().SendV1Async(
			request,
			new() { Instance = new WorkflowInstanceId { InstanceId = "test" }, StepName = "Sqs/Send" },
			TestContext.Current.CancellationToken);
}
