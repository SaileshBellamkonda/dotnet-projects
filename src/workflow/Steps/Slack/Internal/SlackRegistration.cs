// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Slack.Internal;

/// <summary>What the registration of the steps and that of the approval gate share.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class SlackRegistration
{
	/// <summary>The prefix of the names under which the library calls a connection.</summary>
	public const string STEP_PREFIX = "Slack/";

	/// <summary>Registers what belongs to the <c>slack</c> connection type.</summary>
	/// <param name="services">The services.</param>
	/// <param name="ownerStepPrefixes">The step name prefixes that may use a connection of the type when it names no steps.</param>
	public static void AddConnectionType(IServiceCollection services, IReadOnlyList<string> ownerStepPrefixes)
	{
		// Not TryAdd: each registration adds its own prefixes, and the connections join them.
		_ = services.AddSingleton(new GuardedConnectionType(SlackConnectionType.NAME, ownerStepPrefixes));
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IRateLimitHintParser, SlackRateLimitHintParser>());
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IConnectionTester, SlackConnectionTester>(static provider => new SlackConnectionTester(
			provider.GetRequiredService<IConnectionHttpClientProvider>(),
			provider.GetService<TimeProvider>() ?? TimeProvider.System)));
	}

	/// <summary>Says whether the connection services a Slack call needs are registered.</summary>
	/// <param name="registered">Asks the services what they hold.</param>
	/// <returns><see langword="true"/> when all of them are.</returns>
	public static bool HasConnectionServices(IServiceProviderIsService registered)
		=> registered.IsService(typeof(IConnectionSource))
			&& registered.IsService(typeof(IConnectionHttpClientProvider))
			&& registered.IsService(typeof(IConnectionRedactor));
}
