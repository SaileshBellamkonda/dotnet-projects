// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves what <c>AddOpsRotaPlusSlack</c> registers, with and without a service key.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusSlackRegistrationTests
{
	[Theory]
	[InlineData(null)]
	[InlineData("tenant")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusSlack_CalledTwice_RegistersOneResolvableService(string? serviceKey)
	{
		ServiceCollection services = new();
		services.AddOpsRotaPlusSlack(serviceKey);
		services.AddOpsRotaPlusSlack(serviceKey);
		services.Configure<OpsRotaPlusSlackOptions>(serviceKey ?? Options.DefaultName, static options =>
		{
			options.BotToken = "xoxb-placeholder";
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		AssertRegistration<IOpsRotaPlusSlackNotificationService>(services, provider, serviceKey);
	}

	/// <summary>Asserts that the transient service of the key is registered once and resolves.</summary>
	private static void AssertRegistration<TService>(ServiceCollection services, ServiceProvider provider, string? serviceKey)
		where TService : class
	{
		ServiceDescriptor registration = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(TService));
		Assert.Equal(ServiceLifetime.Transient, registration.Lifetime);
		Assert.Equal(serviceKey, registration.ServiceKey);
		TService first = provider.GetRequiredKeyedService<TService>(serviceKey);
		Assert.NotSame(first, provider.GetRequiredKeyedService<TService>(serviceKey));
	}
}
