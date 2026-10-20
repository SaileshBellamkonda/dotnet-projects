// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves what <c>AddOpsRotaPlusAzureNotificationHubs</c> registers, with and without a service key.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusAzureNotificationHubsRegistrationTests
{
	[Theory]
	[InlineData(null)]
	[InlineData("tenant")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusAzureNotificationHubs_CalledTwice_RegistersOneResolvableService(string? serviceKey)
	{
		ServiceCollection services = new();
		services.AddOpsRotaPlusAzureNotificationHubs(serviceKey);
		services.AddOpsRotaPlusAzureNotificationHubs(serviceKey);
		services.Configure<OpsRotaPlusAzureNotificationHubsOptions>(serviceKey ?? Options.DefaultName, static options =>
		{
			options.ConnectionString = "Endpoint=sb://hub.example.test/;SharedAccessKeyName=name;SharedAccessKey=cGxhY2Vob2xkZXI=";
			options.HubName = "hub";
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		AssertRegistration<IOpsRotaPlusPushNotificationService>(services, provider, serviceKey);
	}

	/// <summary>Asserts that the singleton service of the key is registered once and resolves.</summary>
	private static void AssertRegistration<TService>(ServiceCollection services, ServiceProvider provider, string? serviceKey)
		where TService : class
	{
		ServiceDescriptor registration = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(TService));
		Assert.Equal(ServiceLifetime.Singleton, registration.Lifetime);
		Assert.Equal(serviceKey, registration.ServiceKey);
		TService first = provider.GetRequiredKeyedService<TService>(serviceKey);
		Assert.Same(first, provider.GetRequiredKeyedService<TService>(serviceKey));
	}
}
