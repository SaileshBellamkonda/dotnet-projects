// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.Workflow.Steps.Teams.Internal;

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>Extension methods that register the Microsoft Teams steps.</summary>
public static class WorkflowStepsTeamsWorkerBuilderExtensions
{
	/// <summary>Registers <see cref="ITeamsSteps"/> and the <c>teamsbot</c> and <c>teamswebhook</c> connection types.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to configure.</param>
	/// <param name="serviceKey">
	/// The service key of the steps, whose names are then prefixed with the key and a slash, or <see langword="null"/> or blank for the unkeyed steps.
	/// </param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">Thrown when the host starts without the connection services.</exception>
	/// <remarks>
	/// The host registers the connection services with <c>AddConnections</c>. A connection of either type that names no <c>AllowedSteps</c> is for the
	/// Teams steps and the approval gate only.
	/// </remarks>
	public static IWorkflowWorkerBuilder AddTeamsSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;

		_ = builder.Services.AddOptions<TeamsStartCheck>(key ?? Options.DefaultName)
			.Validate<IServiceProviderIsService>(
				static (_, registered) => TeamsRegistration.HasConnectionServices(registered),
				"The Teams steps need the connection services: call AddConnections.")
			.ValidateOnStart();

		// The unprefixed name stays with a service key, because the approval gate calls under it.
		string[] owners = key is null ? [TeamsRegistration.STEP_PREFIX] : [$"{key}/{TeamsRegistration.STEP_PREFIX}", TeamsRegistration.STEP_PREFIX];
		TeamsRegistration.AddConnectionTypes(builder.Services, owners);

		builder.Services.TryAddKeyedTransient<ITeamsSteps>(key, static (provider, _) => new TeamsSteps(
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<IConnectionHttpClientProvider>(),
			provider.GetRequiredService<IConnectionRedactor>(),
			provider.GetService<TimeProvider>() ?? TimeProvider.System,
			provider.GetService<ILogger<TeamsSteps>>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<ITeamsSteps>(serviceKey);
	}
}
