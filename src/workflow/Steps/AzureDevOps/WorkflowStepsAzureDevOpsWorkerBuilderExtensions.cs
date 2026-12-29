// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.AzureDevOps.Internal;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>Extension methods that register the Azure DevOps steps in Workflow.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public static class WorkflowStepsAzureDevOpsWorkerBuilderExtensions
{
	private const string STEP_PREFIX = "AzureDevOps/";

	/// <summary>Registers <see cref="IAzureDevOpsSteps"/> and its steps with the Workflow worker builder.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to configure.</param>
	/// <param name="serviceKey">
	/// The service key, which prefixes the step names; <see langword="null"/> or blank for the unkeyed registration.
	/// </param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">Thrown when the host starts without the connection services.</exception>
	/// <remarks>
	/// The host registers the connection services, before or after this call, with <c>AddConnections</c>. Without <c>AllowedSteps</c>, a connection
	/// of type <c>azuredevops</c> can be used by the Azure DevOps steps only; with it, by the steps it names.
	/// </remarks>
	public static IWorkflowWorkerBuilder AddAzureDevOpsSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;

		_ = builder.Services.AddOptions<AzureDevOpsStartCheck>(key ?? Options.DefaultName)
			.Validate<IServiceProviderIsService>(
				static (_, registered) => registered.IsService(typeof(IConnectionSource))
					&& registered.IsService(typeof(IConnectionHttpClientProvider))
					&& registered.IsService(typeof(IConnectionRedactor)),
				"The Azure DevOps steps need the connection services: call AddConnections.")
			.ValidateOnStart();

		string[] owners = [key is null ? STEP_PREFIX : $"{key}/{STEP_PREFIX}"];

		// Not TryAdd: each registration adds its own prefix, and the connections join them.
		_ = builder.Services.AddSingleton(new GuardedConnectionType(AzureDevOpsConnectionType.NAME, owners));
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IRateLimitHintParser, AzureDevOpsRateLimitHintParser>());
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IConnectionTester, AzureDevOpsConnectionTester>(
			static provider => new AzureDevOpsConnectionTester(
				provider.GetRequiredService<IConnectionHttpClientProvider>(),
				provider.GetService<TimeProvider>() ?? TimeProvider.System)));

		builder.Services.TryAddSingleton(static provider => new AzureDevOpsIdentities(provider.GetRequiredService<IConnectionSource>()));

		builder.Services.TryAddKeyedTransient<IAzureDevOpsSteps>(key, static (provider, _) => new AzureDevOpsSteps(
			new AzureDevOpsClient(
				provider.GetRequiredService<IConnectionSource>(),
				provider.GetRequiredService<IConnectionHttpClientProvider>(),
				provider.GetRequiredService<IConnectionRedactor>(),
				provider.GetService<TimeProvider>() ?? TimeProvider.System,
				provider.GetService<ILogger<AzureDevOpsSteps>>()),
			provider.GetRequiredService<AzureDevOpsIdentities>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<IAzureDevOpsSteps>(serviceKey);
	}
}
