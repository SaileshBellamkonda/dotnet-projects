// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.Workflow.Builder;
using GoldBull.Workflow.Steps.Kubernetes.Internal;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>Registers the Kubernetes steps and workflows.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public static class WorkflowStepsKubernetesWorkerBuilderExtensions
{
	private const string STEP_PREFIX = "Kubernetes/";

	/// <summary>Registers <see cref="IKubernetesSteps"/> and its steps.</summary>
	/// <param name="builder">The worker.</param>
	/// <param name="serviceKey">The service key, which prefixes the step names; <see langword="null"/> or blank for the unkeyed registration.</param>
	/// <returns>The same builder for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The host registers the connections with <c>AddConnections</c> and sets the <see cref="KubernetesStepOptions"/> of the key; they are checked when
	/// the host starts. Without <c>AllowedSteps</c>, a connection of type <c>kubernetes</c> can be used by these steps only.
	/// </remarks>
	public static IWorkflowWorkerBuilder AddKubernetesSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;

		_ = builder.Services.AddOptions<KubernetesStepOptions>(key ?? Options.DefaultName)
			.Validate(static options => KubernetesGuard.IsValid(options),
				"KubernetesStepOptions: a kind is written as group and kind, such as 'apps/Deployment' or 'core/Secret', and is no List kind; a verb is a step name; no entry is '*'; the limits are in range.")
			.Validate<IServiceProviderIsService>(
				static (_, registered) => registered.IsService(typeof(IConnectionSource)) && registered.IsService(typeof(IConnectionRedactor))
					&& registered.IsService(typeof(IConnectionSecrets)),
				"The Kubernetes steps need the connection services: call AddConnections.")
			.ValidateOnStart();

		// Not TryAdd: each registration adds its own prefix, and the connections join them.
		_ = builder.Services.AddSingleton(new GuardedConnectionType(KubernetesCluster.TYPE, [key is null ? STEP_PREFIX : $"{key}/{STEP_PREFIX}"]));
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IConnectionTester, KubernetesConnectionTester>(static provider => new KubernetesConnectionTester(
			provider.GetRequiredService<IConnectionSecrets>(),
			provider.GetRequiredService<IConnectionRedactor>(),
			provider.GetService<TimeProvider>() ?? TimeProvider.System)));

		builder.Services.TryAddKeyedTransient<IKubernetesSteps>(key, (provider, _) => new KubernetesSteps(
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<IConnectionSecrets>(),
			provider.GetRequiredService<IConnectionRedactor>(),
			provider.GetRequiredService<IOptionsMonitor<KubernetesStepOptions>>().Get(key ?? Options.DefaultName),
			provider.GetService<ILogger<KubernetesSteps>>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<IKubernetesSteps>(serviceKey);
	}

	/// <summary>Registers the workflows <c>Kubernetes/RunJob</c> and <c>Kubernetes/WaitForRollout</c>, which call the unkeyed steps.</summary>
	/// <param name="builder">The worker.</param>
	/// <returns>The same builder for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	public static IWorkflowWorkerBuilder AddKubernetesWorkflows(this IWorkflowWorkerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		_ = builder.AddAnnotatedWorkflowsFrom(typeof(KubernetesRunJobWorkflow));
		return builder.AddAnnotatedWorkflowsFrom(typeof(KubernetesWaitForRolloutWorkflow));
	}
}
