// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Engine;
using GoldBull.Workflow.Steps.Slack.Internal;

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>Extension methods that register the Slack approval gate.</summary>
public static class SlackWorkflowApprovalGateServiceCollectionExtensions
{
	/// <summary>Registers a <see cref="SlackWorkflowApprovalGate"/> as a singleton.</summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to configure.</param>
	/// <param name="configure">Sets the task hub, the connection and the routes.</param>
	/// <param name="serviceKey">
	/// The service key of the gate, which also separates its cards in the message store; <see langword="null"/> or blank for the unkeyed gate.
	/// </param>
	/// <returns>The <see cref="IServiceCollection"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">
	/// Thrown when <paramref name="services"/> or <paramref name="configure"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="OptionsValidationException">
	/// Thrown when the host starts with options that are not complete, or without the connection services.
	/// </exception>
	/// <remarks>
	/// The gate is not run by this call: give it to <c>AddWorkflowApprovalGate</c>, alone or inside a <c>CompositeWorkflowApprovalGate</c>. The host
	/// registers the connection services with <c>AddConnections</c>. It keeps the posted cards in the registered
	/// <see cref="IWorkflowChatMessageStore"/>, or else in one in memory.
	/// </remarks>
	public static IServiceCollection AddSlackWorkflowApprovalGate(
		this IServiceCollection services, Action<SlackWorkflowApprovalGateOptions> configure, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configure);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		string optionsName = key ?? Options.DefaultName;

		_ = services.AddOptions<SlackWorkflowApprovalGateOptions>(optionsName)
			.Configure(configure)
			.Validate(
				static options => !string.IsNullOrWhiteSpace(options.TaskHub) && options.TaskHub.Length <= WorkflowChatCardValue.MAXIMUM_NAME_LENGTH
					&& !options.TaskHub.Any(char.IsControl),
				"SlackWorkflowApprovalGateOptions.TaskHub must name the task hub of the approvals.")
			.Validate(static options => !string.IsNullOrWhiteSpace(options.Connection), "SlackWorkflowApprovalGateOptions.Connection must name a connection.")
			.Validate(
				static options => options.Routes.All(static route => !string.IsNullOrWhiteSpace(route.Value)),
				"SlackWorkflowApprovalGateOptions.Routes must give each group a channel.")
			.Validate<IServiceProviderIsService>(
				static (_, registered) => SlackRegistration.HasConnectionServices(registered),
				"The Slack approval gate needs the connection services: call AddConnections.")
			.ValidateOnStart();

		SlackRegistration.AddConnectionType(services, [SlackRegistration.STEP_PREFIX]);
		services.TryAddSingleton<IWorkflowChatMessageStore>(static _ => new InMemoryWorkflowChatMessageStore());
		services.TryAddKeyedSingleton(key, (provider, _) =>
		{
			// Read first: a host without the connection services gets the failure of the validator, which says what to call
			SlackWorkflowApprovalGateOptions options = provider.GetRequiredService<IOptionsMonitor<SlackWorkflowApprovalGateOptions>>().Get(optionsName);
			ILogger<SlackWorkflowApprovalGate>? logger = provider.GetService<ILogger<SlackWorkflowApprovalGate>>();
			TimeProvider clock = provider.GetService<TimeProvider>() ?? TimeProvider.System;
			SlackApi api = new(
				provider.GetRequiredService<IConnectionSource>(),
				provider.GetRequiredService<IConnectionHttpClientProvider>(),
				provider.GetRequiredService<IConnectionRedactor>(),
				clock,
				logger);

			// Two gates can show one approval, so each keeps its cards under a name of its own
			string cards = key is null ? SlackConnectionType.NAME : $"{SlackConnectionType.NAME}:{key}";
			return new SlackWorkflowApprovalGate(api, provider.GetRequiredService<IWorkflowChatMessageStore>(), options, cards, clock, logger);
		});

		return services;
	}
}
