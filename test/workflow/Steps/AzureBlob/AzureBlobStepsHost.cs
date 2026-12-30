// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Azure.Core;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>A host with the steps, the real connection services and a connection named <see cref="NAME"/>.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class AzureBlobStepsHost
{
	public const string NAME = "store";

	public const string ACCOUNT = "devaccount";

	// A shared key is Base64, so this one is too
	public const string ACCOUNT_KEY = "enE5LWF6dXJlLWFjY291bnQta2V5LWZvci10ZXN0cw==";

	/// <summary>The connection string of an account at <paramref name="address"/>, addressed path style as an emulator is.</summary>
	public static string ConnectionString(string address, string key = ACCOUNT_KEY)
		=> $"DefaultEndpointsProtocol={new Uri(address).Scheme};AccountName={ACCOUNT};AccountKey={key};BlobEndpoint={address.TrimEnd('/')}/{ACCOUNT};";

	/// <summary>The configuration of the connection, with some settings replaced or, with a <see langword="null"/> value, removed.</summary>
	public static Dictionary<string, string?> Connection(string address, params (string Key, string? Value)[] changes)
	{
		Dictionary<string, string?> settings = new()
		{
			[$"Connections:{NAME}:Type"] = "azure-storage",
			[$"Connections:{NAME}:ConnectionString"] = ConnectionString(address),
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
		Dictionary<string, string?> settings, Action<AzureBlobStepOptions>? options = null, ILoggerFactory? log = null,
		TokenCredential? credential = null)
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(configuration);
		_ = services.AddConnections(configuration);
		if (credential is not null)
		{
			_ = services.AddKeyedSingleton(NAME, credential);
		}

		_ = services.AddWorkflowWorker(static builder => builder.AddAzureBlobSteps());
		if (log is not null)
		{
			_ = services.Replace(ServiceDescriptor.Singleton(log)).AddSingleton(typeof(ILogger<>), typeof(Logger<>));
		}

		_ = services.Configure<AzureBlobStepOptions>(Microsoft.Extensions.Options.Options.DefaultName, static defaults => defaults.AllowPlaintext = true);
		if (options is not null)
		{
			_ = services.Configure(Microsoft.Extensions.Options.Options.DefaultName, options);
		}

		return services.BuildServiceProvider();
	}

	/// <summary>The context the engine gives a step of this name.</summary>
	public static StepRunContext Context(string stepName)
		=> new() { Instance = new WorkflowInstanceId { InstanceId = "test" }, StepName = stepName };

	public static Task<AzureBlobPutResultV1> PutAsync(this IServiceProvider provider, AzureBlobPutRequestV1 request)
		=> provider.GetRequiredService<IAzureBlobSteps>().PutV1Async(request, Context("AzureBlob/Put"), TestContext.Current.CancellationToken);

	public static Task<AzureBlobGetResultV1> GetAsync(this IServiceProvider provider, AzureBlobGetRequestV1 request)
		=> provider.GetRequiredService<IAzureBlobSteps>().GetV1Async(request, Context("AzureBlob/Get"), TestContext.Current.CancellationToken);

	public static Task<AzureBlobListResultV1> ListAsync(this IServiceProvider provider, AzureBlobListRequestV1 request)
		=> provider.GetRequiredService<IAzureBlobSteps>().ListV1Async(request, Context("AzureBlob/List"), TestContext.Current.CancellationToken);

	public static Task<AzureBlobDeleteResultV1> DeleteAsync(this IServiceProvider provider, AzureBlobDeleteRequestV1 request)
		=> provider.GetRequiredService<IAzureBlobSteps>().DeleteV1Async(request, Context("AzureBlob/Delete"), TestContext.Current.CancellationToken);

	public static Task<AzureBlobSignedLinkResultV1> SignedLinkAsync(this IServiceProvider provider, AzureBlobSignedLinkRequestV1 request)
		=> provider.GetRequiredService<IAzureBlobSteps>().SignedLinkV1Async(request, Context("AzureBlob/SignedLink"), TestContext.Current.CancellationToken);
}
