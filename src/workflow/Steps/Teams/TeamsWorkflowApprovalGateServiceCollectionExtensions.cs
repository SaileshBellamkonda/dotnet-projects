// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Engine;
using GoldBull.Workflow.Steps.Teams.Internal;

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>Extension methods that register the Teams approval gate.</summary>
public static class TeamsWorkflowApprovalGateServiceCollectionExtensions
{
	/// <summary>Registers a <see cref="TeamsWorkflowApprovalGate"/> as a singleton.</summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to configure.</param>
	/// <param name="configure">Sets the task hub, the routes and the approvals screen.</param>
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
	public static IServiceCollection AddTeamsWorkflowApprovalGate(
		this IServiceCollection services, Action<TeamsWorkflowApprovalGateOptions> configure, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configure);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		string optionsName = key ?? Options.DefaultName;

		_ = services.AddOptions<TeamsWorkflowApprovalGateOptions>(optionsName)
			.Configure(configure)
			.Validate(
				static options => !string.IsNullOrWhiteSpace(options.TaskHub) && options.TaskHub.Length <= WorkflowChatCardValue.MAXIMUM_NAME_LENGTH
					&& !options.TaskHub.Any(char.IsControl),
				"TeamsWorkflowApprovalGateOptions.TaskHub must name the task hub of the approvals.")
			.Validate(
				static options => options.Routes.Values.All(static route => route is not null && !string.IsNullOrWhiteSpace(route.Connection)
					&& (route.ConversationId is null || !string.IsNullOrWhiteSpace(route.ConversationId))),
				"TeamsWorkflowApprovalGateOptions.Routes must give each route a connection, and a conversation or none.")
			.Validate(
				static options => options.ApprovalsScreenAddress is { } screen
					? IsScreen(screen)
					: options.Routes.Values.All(static route => route?.ConversationId is not null),
				"TeamsWorkflowApprovalGateOptions.ApprovalsScreenAddress must be an https address without query or fragment, which a webhook route needs.")
			.Validate<IServiceProviderIsService>(
				static (_, registered) => TeamsRegistration.HasConnectionServices(registered),
				"The Teams approval gate needs the connection services: call AddConnections.")
			.ValidateOnStart();

		TeamsRegistration.AddConnectionTypes(services, [TeamsRegistration.STEP_PREFIX]);
		services.TryAddSingleton<IWorkflowChatMessageStore>(static _ => new InMemoryWorkflowChatMessageStore());
		services.TryAddKeyedSingleton(key, (provider, _) =>
		{
			// Read first: a host without the connection services gets the failure of the validator, which says what to call
			TeamsWorkflowApprovalGateOptions options = provider.GetRequiredService<IOptionsMonitor<TeamsWorkflowApprovalGateOptions>>().Get(optionsName);
			ILogger<TeamsWorkflowApprovalGate>? logger = provider.GetService<ILogger<TeamsWorkflowApprovalGate>>();
			TimeProvider clock = provider.GetService<TimeProvider>() ?? TimeProvider.System;
			TeamsApi api = new(
				provider.GetRequiredService<IConnectionSource>(),
				provider.GetRequiredService<IConnectionHttpClientProvider>(),
				provider.GetRequiredService<IConnectionRedactor>(),
				clock,
				logger);

			// Two gates can show one approval, so each keeps its cards under a name of its own
			string cards = key is null ? "teams" : $"teams:{key}";
			return new TeamsWorkflowApprovalGate(api, provider.GetRequiredService<IWorkflowChatMessageStore>(), options, cards, clock, logger);
		});

		return services;
	}

	private static bool IsScreen(Uri address)
		=> address.IsAbsoluteUri && address.Scheme == Uri.UriSchemeHttps && address.Query.Length == 0 && address.Fragment.Length == 0
			&& address.UserInfo.Length == 0;
}
