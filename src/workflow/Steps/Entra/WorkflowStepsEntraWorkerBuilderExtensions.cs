// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.Workflow.Steps.Entra.Internal;

namespace GoldBull.Workflow.Steps.Entra;

/// <summary>Registers the Entra steps with a Workflow worker.</summary>
public static class WorkflowStepsEntraWorkerBuilderExtensions
{
	/// <summary>Registers <see cref="IEntraSteps"/> and the guard of the connection type <c>entra</c>.</summary>
	/// <param name="builder">The worker to register with.</param>
	/// <param name="serviceKey">A key for a second registration with its own <see cref="EntraStepOptions"/>; the step names start with it.</param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">Thrown when the host starts without the connection services, or with an option that cannot be used.</exception>
	/// <remarks>
	/// The host registers the connection services, before or after this call, with <c>AddConnections</c>. The connection type <c>entra</c> is
	/// guarded: another step reaches such a connection only when its allowed steps name it.
	/// </remarks>
	public static IWorkflowWorkerBuilder AddEntraSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		string optionsName = key ?? Options.DefaultName;

		_ = builder.Services.AddOptions<EntraStepOptions>(optionsName)
			.Validate(static options => options.AllowedUserDomains.All(EntraSteps.IsDomain), "EntraStepOptions.AllowedUserDomains must be domain names.")
			.Validate(static options => options.AllowedGroupIds.All(static id => Guid.TryParseExact(id, "D", out _)), "EntraStepOptions.AllowedGroupIds must be object ids.")
			.Validate(static options => options.AllowedWriteOperations.All(EntraSteps.IsWriteOperation), "EntraStepOptions.AllowedWriteOperations holds a name that is no write step.")
			.Validate(static options => options.MaxResults is > 0 and <= 999, "EntraStepOptions.MaxResults must be between 1 and 999.")
			.ValidateOnStart();

		_ = builder.Services.AddOptions<EntraStartCheck>(optionsName)
			.Validate<IServiceProviderIsService>(
				static (_, registered) => registered.IsService(typeof(IConnectionSource))
					&& registered.IsService(typeof(IConnectionHttpClientProvider))
					&& registered.IsService(typeof(IConnectionRedactor)),
				"The Entra steps need the connection services: call AddConnections.")
			.ValidateOnStart();

		// Not TryAdd: each registration adds its own prefix, and the connections join them
		string[] owners = [key is null ? EntraSteps.STEP_PREFIX : $"{key}/{EntraSteps.STEP_PREFIX}"];
		_ = builder.Services.AddSingleton(new GuardedConnectionType(EntraSteps.CONNECTION_TYPE, owners));

		builder.Services.TryAddKeyedTransient<IEntraSteps>(key, (provider, _) => new EntraSteps(
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<IConnectionHttpClientProvider>(),
			provider.GetRequiredService<IConnectionRedactor>(),
			provider.GetRequiredService<IOptionsMonitor<EntraStepOptions>>().Get(optionsName),
			provider.GetService<ILogger<EntraSteps>>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<IEntraSteps>(serviceKey);
	}
}
