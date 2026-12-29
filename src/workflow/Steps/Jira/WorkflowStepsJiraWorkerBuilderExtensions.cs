// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.Workflow.Steps.Jira.Internal;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>Extension methods that register the Jira and Jira Service Management steps in Workflow.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public static class WorkflowStepsJiraWorkerBuilderExtensions
{
	private const string STEP_PREFIX = "Jira/";

	private const string SERVICE_DESK_STEP_PREFIX = "JiraServiceDesk/";

	/// <summary>Registers <see cref="IJiraSteps"/> and its steps with the Workflow worker builder.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to configure.</param>
	/// <param name="serviceKey">
	/// The service key, which prefixes the step names; <see langword="null"/> or blank for the unkeyed registration.
	/// </param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">Thrown when the host starts without the connection services.</exception>
	/// <remarks>
	/// The host registers the connection services, before or after this call, with <c>AddConnections</c>. Without <c>AllowedSteps</c>, a connection
	/// of type <c>jira</c> can be used by the steps registered here and by <see cref="AddJiraServiceDeskSteps"/> only; with it, by the steps it names.
	/// </remarks>
	public static IWorkflowWorkerBuilder AddJiraSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = Register(builder, serviceKey, STEP_PREFIX);
		builder.Services.TryAddKeyedTransient<IJiraSteps>(key, static (provider, _) => new JiraSteps(
			Client<JiraSteps>(provider),
			provider.GetRequiredService<JiraIdentities>(),
			provider.GetRequiredService<JiraRecentIssues>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<IJiraSteps>(serviceKey);
	}

	/// <summary>Registers <see cref="IJiraServiceDeskSteps"/> and its steps with the Workflow worker builder.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to configure.</param>
	/// <param name="serviceKey">
	/// The service key, which prefixes the step names; <see langword="null"/> or blank for the unkeyed registration.
	/// </param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">Thrown when the host starts without the connection services.</exception>
	/// <remarks>
	/// The host registers the connection services, before or after this call, with <c>AddConnections</c>. Without <c>AllowedSteps</c>, a connection
	/// of type <c>jira</c> can be used by the steps registered here and by <see cref="AddJiraSteps"/> only; with it, by the steps it names.
	/// </remarks>
	public static IWorkflowWorkerBuilder AddJiraServiceDeskSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = Register(builder, serviceKey, SERVICE_DESK_STEP_PREFIX);
		builder.Services.TryAddKeyedTransient<IJiraServiceDeskSteps>(key, static (provider, _) => new JiraServiceDeskSteps(
			Client<JiraServiceDeskSteps>(provider),
			provider.GetRequiredService<JiraIdentities>(),
			provider.GetRequiredService<JiraRecentIssues>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<IJiraServiceDeskSteps>(serviceKey);
	}

	// What both registrations share; returns the key of the service
	private static string? Register(IWorkflowWorkerBuilder builder, string? serviceKey, string stepPrefix)
	{
		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;

		_ = builder.Services.AddOptions<JiraStartCheck>(key ?? Options.DefaultName)
			.Validate<IServiceProviderIsService>(
				static (_, registered) => registered.IsService(typeof(IConnectionSource))
					&& registered.IsService(typeof(IConnectionHttpClientProvider))
					&& registered.IsService(typeof(IConnectionRedactor)),
				"The Jira steps need the connection services: call AddConnections.")
			.ValidateOnStart();

		string[] owners = [key is null ? stepPrefix : $"{key}/{stepPrefix}"];

		// Not TryAdd: each registration adds its own prefix, and the connections join them.
		_ = builder.Services.AddSingleton(new GuardedConnectionType(JiraConnectionType.NAME, owners));
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IRateLimitHintParser, JiraRateLimitHintParser>());
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IConnectionTester, JiraConnectionTester>(
			static provider => new JiraConnectionTester(
				provider.GetRequiredService<IConnectionHttpClientProvider>(),
				provider.GetService<TimeProvider>() ?? TimeProvider.System)));

		// One of each, so that a connection is asked who it is once and every registration knows the new issues
		builder.Services.TryAddSingleton(static provider => new JiraIdentities(provider.GetRequiredService<IConnectionSource>()));
		builder.Services.TryAddSingleton<JiraRecentIssues>();

		return key;
	}

	private static JiraClient Client<TSteps>(IServiceProvider provider) => new(
		provider.GetRequiredService<IConnectionSource>(),
		provider.GetRequiredService<IConnectionHttpClientProvider>(),
		provider.GetRequiredService<IConnectionRedactor>(),
		provider.GetService<TimeProvider>() ?? TimeProvider.System,
		provider.GetService<ILogger<TSteps>>());
}
