// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.Workflow.Steps.GitLab.Internal;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>Extension methods that register the GitLab steps in Workflow.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public static class WorkflowStepsGitLabWorkerBuilderExtensions
{
	private const string STEP_PREFIX = "GitLab/";

	/// <summary>Registers <see cref="IGitLabSteps"/> and its steps with the Workflow worker builder.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to configure.</param>
	/// <param name="serviceKey">
	/// The service key, which prefixes the step names; <see langword="null"/> or blank for the unkeyed registration.
	/// </param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">Thrown when the host starts without the connection services.</exception>
	/// <remarks>
	/// The host registers the connection services, before or after this call, with <c>AddConnections</c>. Without <c>AllowedSteps</c>, a connection
	/// of type <c>gitlab</c> can be used by the GitLab steps only; with it, by the steps it names.
	/// </remarks>
	public static IWorkflowWorkerBuilder AddGitLabSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;

		_ = builder.Services.AddOptions<GitLabStartCheck>(key ?? Options.DefaultName)
			.Validate<IServiceProviderIsService>(
				static (_, registered) => registered.IsService(typeof(IConnectionSource))
					&& registered.IsService(typeof(IConnectionHttpClientProvider))
					&& registered.IsService(typeof(IConnectionRedactor)),
				"The GitLab steps need the connection services: call AddConnections.")
			.ValidateOnStart();

		string[] owners = [key is null ? STEP_PREFIX : $"{key}/{STEP_PREFIX}"];

		// Not TryAdd: each registration adds its own prefix, and the connections join them.
		_ = builder.Services.AddSingleton(new GuardedConnectionType(GitLabConnectionType.NAME, owners));
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IRateLimitHintParser, GitLabRateLimitHintParser>());
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IConnectionTester, GitLabConnectionTester>(static provider => new GitLabConnectionTester(
			provider.GetRequiredService<IConnectionHttpClientProvider>(),
			provider.GetService<TimeProvider>() ?? TimeProvider.System)));

		// One for the host, so that each connection is asked once who it is
		builder.Services.TryAddSingleton(static provider => new GitLabIdentities(provider.GetRequiredService<IConnectionSource>()));

		builder.Services.TryAddKeyedTransient<IGitLabSteps>(key, static (provider, _) => new GitLabSteps(
			new GitLabClient(
				provider.GetRequiredService<IConnectionSource>(),
				provider.GetRequiredService<IConnectionHttpClientProvider>(),
				provider.GetRequiredService<IConnectionRedactor>(),
				provider.GetService<TimeProvider>() ?? TimeProvider.System,
				provider.GetService<ILogger<GitLabSteps>>()),
			provider.GetRequiredService<GitLabIdentities>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<IGitLabSteps>(serviceKey);
	}
}
