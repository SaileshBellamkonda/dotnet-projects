// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.RabbitMq.Internal;

/// <summary>What the registration of the steps and that of a consumer share.</summary>
internal static class RabbitMqRegistration
{
	/// <summary>Registers the connector, the tester and the check for the connection services.</summary>
	/// <param name="services">The services.</param>
	/// <param name="checkName">The name of the registration that needs them.</param>
	public static void AddShared(IServiceCollection services, string checkName)
	{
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
			provider.GetService<TimeProvider>() ?? TimeProvider.System)));
	}
}
