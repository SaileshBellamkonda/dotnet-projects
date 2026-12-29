// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.Workflow.Steps.GitHub.Internal;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>Extension methods that register the GitHub steps in Workflow.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public static class WorkflowStepsGitHubWorkerBuilderExtensions
{
	private const string STEP_PREFIX = "GitHub/";

	/// <summary>Registers <see cref="IGitHubSteps"/> and its steps with the Workflow worker builder.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to configure.</param>
	/// <param name="serviceKey">
	/// The service key, which prefixes the step names; <see langword="null"/> or blank for the unkeyed registration.
	/// </param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">Thrown when the host starts without the connection services.</exception>
	/// <remarks>
	/// The host registers the connection services, before or after this call, with <c>AddConnections</c>. Without <c>AllowedSteps</c>, a connection
	/// of type <c>github</c> can be used by the GitHub steps only; with it, by the steps it names. The call also registers the authentication kind
	/// <c>GitHubApp</c>.
	/// </remarks>
	public static IWorkflowWorkerBuilder AddGitHubSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;

		_ = builder.Services.AddOptions<GitHubStartCheck>(key ?? Options.DefaultName)
			.Validate<IServiceProviderIsService>(
				static (_, registered) => registered.IsService(typeof(IConnectionSource))
					&& registered.IsService(typeof(IConnectionHttpClientProvider))
					&& registered.IsService(typeof(IConnectionRedactor))
					&& registered.IsService(typeof(IConnectionSecrets)),
				"The GitHub steps need the connection services: call AddConnections.")
			.ValidateOnStart();

		string[] owners = [key is null ? STEP_PREFIX : $"{key}/{STEP_PREFIX}"];

		// Not TryAdd: each registration adds its own prefix, and the connections join them.
		_ = builder.Services.AddSingleton(new GuardedConnectionType(GitHubConnectionType.NAME, owners));
		// The registration that AddConnectionAuthenticator makes, which is not in the contracts project
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IConnectionAuthenticator, GitHubAppAuthenticator>());
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IRateLimitHintParser, GitHubRateLimitHintParser>());
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IConnectionTester, GitHubConnectionTester>(static provider => new GitHubConnectionTester(
			provider.GetRequiredService<IConnectionHttpClientProvider>(),
			provider.GetService<TimeProvider>() ?? TimeProvider.System)));

		// One for the host, so that each connection is asked once who it is
		builder.Services.TryAddSingleton(static provider => new GitHubIdentities(
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<IConnectionSecrets>(),
			provider.GetService<TimeProvider>(),
			provider.GetService<ILogger<GitHubAppAuthenticator>>()));

		builder.Services.TryAddKeyedTransient<IGitHubSteps>(key, static (provider, _) => new GitHubSteps(
			new GitHubClient(
				provider.GetRequiredService<IConnectionSource>(),
				provider.GetRequiredService<IConnectionHttpClientProvider>(),
				provider.GetRequiredService<IConnectionRedactor>(),
				provider.GetService<TimeProvider>() ?? TimeProvider.System,
				provider.GetService<ILogger<GitHubSteps>>()),
			provider.GetRequiredService<GitHubIdentities>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<IGitHubSteps>(serviceKey);
	}
}
