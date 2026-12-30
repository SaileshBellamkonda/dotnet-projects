// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using Azure.Core;

using GoldBull.Workflow.Steps.AzureBlob.Internal;

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>Extension methods that register the AzureBlob steps in Workflow.</summary>
public static class WorkflowStepsAzureBlobWorkerBuilderExtensions
{
	/// <summary>Registers <see cref="IAzureBlobSteps"/>, its steps and the tester of the connection type <c>azure-storage</c>.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to configure.</param>
	/// <param name="serviceKey">
	/// The service key, which also names the <see cref="AzureBlobStepOptions"/> and prefixes the step names; <see langword="null"/> or blank for the
	/// unkeyed registration.
	/// </param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">
	/// Thrown when the host starts without the connection services, or with options that cannot be used.
	/// </exception>
	/// <remarks>The host registers the connection services, before or after this call, with <c>AddConnections</c>.</remarks>
	public static IWorkflowWorkerBuilder AddAzureBlobSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		string optionsName = key ?? Options.DefaultName;

		_ = builder.Services.AddOptions<AzureBlobStepOptions>(optionsName)
			.Validate(static options => options.MaxInlineBytes > 0, "AzureBlobStepOptions.MaxInlineBytes must be greater than zero.")
			.Validate(static options => options.MaxFileBytes > 0, "AzureBlobStepOptions.MaxFileBytes must be greater than zero.")
			.Validate(static options => options.MaxListEntries is > 0 and <= 1_000, "AzureBlobStepOptions.MaxListEntries must be from 1 to 1000.")
			.Validate(
				static options => options.DefaultLinkLifetime > TimeSpan.Zero && options.DefaultLinkLifetime <= options.MaxLinkLifetime,
				"AzureBlobStepOptions.DefaultLinkLifetime must be greater than zero and at most MaxLinkLifetime.")
			.Validate(static options => options.MaxLinkLifetime <= TimeSpan.FromDays(7), "AzureBlobStepOptions.MaxLinkLifetime must be at most 7 days.")
			.Validate(static options => options.AllowedRoots.All(static root => Path.IsPathFullyQualified(root)), "AzureBlobStepOptions.AllowedRoots must hold absolute paths.")
			.ValidateOnStart();

		_ = builder.Services.AddOptions<AzureBlobStartCheck>(optionsName)
			.Validate<IServiceProviderIsService>(
				static (_, registered) => registered.IsService(typeof(IConnectionSource))
					&& registered.IsService(typeof(IConnectionSecrets))
					&& registered.IsService(typeof(IConnectionRedactor)),
				"The AzureBlob steps need the connection services: call AddConnections.")
			.ValidateOnStart();

		// Not TryAdd: each registration adds its own prefix, and the connections join them.
		_ = builder.Services.AddSingleton(new GuardedConnectionType(AzureBlobConnector.TYPE, [key is null ? "AzureBlob/" : $"{key}/AzureBlob/"]));

		builder.Services.TryAddSingleton(static provider => new AzureBlobConnector(
			provider.GetRequiredService<IConnectionSecrets>(), name => provider.GetKeyedService<TokenCredential>(name)));
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IConnectionTester, AzureBlobConnectionTester>(static provider => new AzureBlobConnectionTester(
			provider.GetRequiredService<AzureBlobConnector>(),
			provider.GetRequiredService<IOptionsMonitor<AzureBlobStepOptions>>(),
			provider.GetService<TimeProvider>() ?? TimeProvider.System)));
		builder.Services.TryAddKeyedTransient<IAzureBlobSteps>(key, (provider, _) => new AzureBlobSteps(
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<AzureBlobConnector>(),
			provider.GetRequiredService<IConnectionRedactor>(),
			provider.GetRequiredService<IOptionsMonitor<AzureBlobStepOptions>>().Get(optionsName),
			provider.GetService<ILogger<AzureBlobSteps>>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<IAzureBlobSteps>(serviceKey);
	}
}
