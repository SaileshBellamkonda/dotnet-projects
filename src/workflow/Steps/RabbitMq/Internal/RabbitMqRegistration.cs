// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.RabbitMq.Internal;

/// <summary>What the registration of the steps and that of a consumer share.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class RabbitMqRegistration
{
	/// <summary>The prefix of the names under which the library calls a connection.</summary>
	public const string STEP_PREFIX = "RabbitMq/";

	/// <summary>Registers the connector, the tester, the guard of the connection type and the check for the connection services.</summary>
	/// <param name="services">The services.</param>
	/// <param name="checkName">The name of the registration that needs them.</param>
	/// <param name="stepPrefix">The prefix of the step names of the registration, which may use a connection that names no steps.</param>
	public static void AddShared(IServiceCollection services, string checkName, string stepPrefix)
	{
		// Not TryAdd: each registration adds its own prefix, and the connections join them.
		_ = services.AddSingleton(new GuardedConnectionType(RabbitMqConnector.TYPE, [stepPrefix]));

		_ = services.AddOptions<RabbitMqStartCheck>(checkName)
			.Validate<IServiceProviderIsService>(
				static (_, registered) => registered.IsService(typeof(IConnectionSource))
					&& registered.IsService(typeof(IConnectionSecrets))
					&& registered.IsService(typeof(IConnectionRedactor)),
				"RabbitMQ needs the connection services: call AddConnections.")
			.ValidateOnStart();

		services.TryAddSingleton(static provider => new RabbitMqConnector(provider.GetRequiredService<IConnectionSecrets>()));
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IConnectionTester, RabbitMqConnectionTester>(static provider => new RabbitMqConnectionTester(
			provider.GetRequiredService<RabbitMqConnector>(),
			provider.GetRequiredService<IOptionsMonitor<RabbitMqStepOptions>>(),
			provider.GetService<TimeProvider>() ?? TimeProvider.System)));
	}
}
