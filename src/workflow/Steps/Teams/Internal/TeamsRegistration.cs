// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Teams.Internal;

/// <summary>What belongs to the registration of the connection types.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class TeamsRegistration
{
	/// <summary>The prefix of the names under which the library calls a connection.</summary>
	public const string STEP_PREFIX = "Teams/";

	/// <summary>Registers what belongs to the <c>teamsbot</c> and <c>teamswebhook</c> connection types.</summary>
	/// <param name="services">The services.</param>
	/// <param name="ownerStepPrefixes">The step name prefixes that may use a connection of either type when it names no steps.</param>
	public static void AddConnectionTypes(IServiceCollection services, IReadOnlyList<string> ownerStepPrefixes)
	{
		// Not TryAdd: each registration adds its own prefixes, and the connections join them.
		_ = services.AddSingleton(new GuardedConnectionType(TeamsConnectionTypes.BOT, ownerStepPrefixes));
		_ = services.AddSingleton(new GuardedConnectionType(TeamsConnectionTypes.WEBHOOK, ownerStepPrefixes));

		services.TryAddEnumerable(ServiceDescriptor.Singleton<IRateLimitHintParser, TeamsBotRateLimitHintParser>());
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IRateLimitHintParser, TeamsWebhookRateLimitHintParser>());

		// A webhook has no tester: the only way to try one is to post to its channel
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IConnectionTester, TeamsBotConnectionTester>(static provider => new TeamsBotConnectionTester(
			provider.GetRequiredService<IConnectionAccessTokenProvider>(),
			provider.GetService<TimeProvider>() ?? TimeProvider.System)));
	}

	/// <summary>Says whether the connection services a Teams call needs are registered.</summary>
	/// <param name="registered">Asks the services what they hold.</param>
	/// <returns><see langword="true"/> when all of them are.</returns>
	public static bool HasConnectionServices(IServiceProviderIsService registered)
		=> registered.IsService(typeof(IConnectionSource))
			&& registered.IsService(typeof(IConnectionHttpClientProvider))
			&& registered.IsService(typeof(IConnectionRedactor));
}
