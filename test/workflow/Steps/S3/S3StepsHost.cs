// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.S3;

/// <summary>A host with the steps, the real connection services and a connection named <see cref="NAME"/>.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class S3StepsHost
{
	public const string NAME = "store";

	public const string ACCESS_KEY = "zq9-access-key-id";

	public const string SECRET_KEY = "zq9 s3 secret key";

	/// <summary>The configuration of the connection, with some settings replaced or, with a <see langword="null"/> value, removed.</summary>
	public static Dictionary<string, string?> Connection(string serviceUrl, params (string Key, string? Value)[] changes)
	{
		Dictionary<string, string?> settings = new()
		{
			[$"Connections:{NAME}:Type"] = "s3",
			[$"Connections:{NAME}:ServiceUrl"] = serviceUrl,
			[$"Connections:{NAME}:Region"] = "us-east-1",
			[$"Connections:{NAME}:ForcePathStyle"] = "true",
			[$"Connections:{NAME}:Auth:AccessKeyId"] = ACCESS_KEY,
			[$"Connections:{NAME}:Auth:SecretAccessKey"] = SECRET_KEY,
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

	/// <summary>Builds the services. Plaintext is allowed unless <paramref name="options"/> says otherwise, as the test stores are on loopback.</summary>
	public static ServiceProvider Services(
		Dictionary<string, string?> settings, Action<S3StepOptions>? options = null, ILoggerFactory? log = null)
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(configuration);
		_ = services.AddConnections(configuration);
		_ = services.AddWorkflowWorker(static builder => builder.AddS3Steps());
		if (log is not null)
		{
			_ = services.Replace(ServiceDescriptor.Singleton(log)).AddSingleton(typeof(ILogger<>), typeof(Logger<>));
		}

		_ = services.Configure<S3StepOptions>(Microsoft.Extensions.Options.Options.DefaultName, static defaults => defaults.AllowPlaintext = true);
		if (options is not null)
		{
			_ = services.Configure(Microsoft.Extensions.Options.Options.DefaultName, options);
		}

		return services.BuildServiceProvider();
	}

	/// <summary>The context the engine gives a step of this name.</summary>
	public static StepRunContext Context(string stepName)
		=> new() { Instance = new WorkflowInstanceId { InstanceId = "test" }, StepName = stepName };

	public static Task<S3PutResultV1> PutAsync(this IServiceProvider provider, S3PutRequestV1 request)
		=> provider.GetRequiredService<IS3Steps>().PutV1Async(request, Context("S3/Put"), TestContext.Current.CancellationToken);

	public static Task<S3GetResultV1> GetAsync(this IServiceProvider provider, S3GetRequestV1 request)
		=> provider.GetRequiredService<IS3Steps>().GetV1Async(request, Context("S3/Get"), TestContext.Current.CancellationToken);

	public static Task<S3ListResultV1> ListAsync(this IServiceProvider provider, S3ListRequestV1 request)
		=> provider.GetRequiredService<IS3Steps>().ListV1Async(request, Context("S3/List"), TestContext.Current.CancellationToken);

	public static Task<S3DeleteResultV1> DeleteAsync(this IServiceProvider provider, S3DeleteRequestV1 request)
		=> provider.GetRequiredService<IS3Steps>().DeleteV1Async(request, Context("S3/Delete"), TestContext.Current.CancellationToken);

	public static Task<S3SignedLinkResultV1> SignedLinkAsync(this IServiceProvider provider, S3SignedLinkRequestV1 request)
		=> provider.GetRequiredService<IS3Steps>().SignedLinkV1Async(request, Context("S3/SignedLink"), TestContext.Current.CancellationToken);
}
