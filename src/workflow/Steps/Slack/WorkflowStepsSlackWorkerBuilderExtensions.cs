// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.Workflow.Steps.Slack.Internal;

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>Extension methods that register the Slack steps in Workflow.</summary>
public static class WorkflowStepsSlackWorkerBuilderExtensions
{
	/// <summary>Registers <see cref="ISlackSteps"/> and its steps with the Workflow worker builder.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to configure.</param>
	/// <param name="serviceKey">
	/// The service key, which prefixes the step names; <see langword="null"/> or blank for the unkeyed registration.
	/// </param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">Thrown when the host starts without the connection services.</exception>
	/// <remarks>
	/// The host registers the connection services, before or after this call, with <c>AddConnections</c>. Without <c>AllowedSteps</c>, a connection
	/// of type <c>slack</c> can be used by the Slack steps only; with it, by the steps it names.
	/// </remarks>
	public static IWorkflowWorkerBuilder AddSlackSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;

		_ = builder.Services.AddOptions<SlackStartCheck>(key ?? Options.DefaultName)
			.Validate<IServiceProviderIsService>(
				static (_, registered) => SlackRegistration.HasConnectionServices(registered),
				"The Slack steps need the connection services: call AddConnections.")
			.ValidateOnStart();

		// The unprefixed name stays with a service key, because the approval gate calls under it.
		string[] owners = key is null ? [SlackRegistration.STEP_PREFIX] : [$"{key}/{SlackRegistration.STEP_PREFIX}", SlackRegistration.STEP_PREFIX];
		SlackRegistration.AddConnectionType(builder.Services, owners);

		builder.Services.TryAddKeyedTransient<ISlackSteps>(key, static (provider, _) => new SlackSteps(
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<IConnectionHttpClientProvider>(),
			provider.GetRequiredService<IConnectionRedactor>(),
			provider.GetService<TimeProvider>() ?? TimeProvider.System,
			provider.GetService<ILogger<SlackSteps>>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<ISlackSteps>(serviceKey);
	}
}
