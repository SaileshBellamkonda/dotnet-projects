// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.Workflow.Builder;
using GoldBull.Workflow.Steps.Ansible.Internal;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Ansible;

/// <summary>Registers the Ansible steps and workflow.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public static class WorkflowStepsAnsibleWorkerBuilderExtensions
{
	private const string STEP_PREFIX = "Ansible/";

	/// <summary>Registers <see cref="IAnsibleSteps"/> and its steps.</summary>
	/// <param name="builder">The worker.</param>
	/// <param name="serviceKey">The service key, which prefixes the step names; <see langword="null"/> or blank for the unkeyed registration.</param>
	/// <returns>The same builder for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The host registers the connections with <c>AddConnections</c> and sets the <see cref="AnsibleStepOptions"/> of the key; they are checked when the
	/// host starts. Without <c>AllowedSteps</c>, a connection of type <c>ansible</c> can be used by these steps only.
	/// </remarks>
	public static IWorkflowWorkerBuilder AddAnsibleSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;

		_ = builder.Services.AddOptions<AnsibleStepOptions>(key ?? Options.DefaultName)
			.Validate(static options => AnsibleGuard.IsValid(options),
				"AnsibleStepOptions: ApiPrefix is a relative path that ends with '/'; no list entry is blank or '*'; SecretExtraVariables are secret: references; MaxOutputLength is in range.")
			.Validate<IServiceProviderIsService>(
				static (_, registered) => registered.IsService(typeof(IConnectionSource)) && registered.IsService(typeof(IConnectionHttpClientProvider))
					&& registered.IsService(typeof(IConnectionRedactor)) && registered.IsService(typeof(IConnectionSecrets)),
				"The Ansible steps need the connection services: call AddConnections.")
			.ValidateOnStart();

		// Not TryAdd: each registration adds its own prefix, and the connections join them.
		_ = builder.Services.AddSingleton(new GuardedConnectionType(AnsibleController.TYPE, [key is null ? STEP_PREFIX : $"{key}/{STEP_PREFIX}"]));

		builder.Services.TryAddKeyedTransient<IAnsibleSteps>(key, (provider, _) => new AnsibleSteps(
			new AnsibleController(
				provider.GetRequiredService<IConnectionSource>(),
				provider.GetRequiredService<IConnectionHttpClientProvider>(),
				provider.GetRequiredService<IConnectionRedactor>(),
				provider.GetService<ILogger<AnsibleSteps>>()),
			provider.GetRequiredService<IConnectionSecrets>(),
			key is null
				? provider.GetRequiredService<IOptions<AnsibleStepOptions>>().Value
				: provider.GetRequiredService<IOptionsMonitor<AnsibleStepOptions>>().Get(key),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<IAnsibleSteps>(serviceKey);
	}

	/// <summary>Registers the workflow <c>Ansible/RunJob</c>, which calls the unkeyed steps.</summary>
	/// <param name="builder">The worker.</param>
	/// <returns>The same builder for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	public static IWorkflowWorkerBuilder AddAnsibleWorkflows(this IWorkflowWorkerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		return builder.AddAnnotatedWorkflowsFrom(typeof(AnsibleRunJobWorkflow));
	}
}
