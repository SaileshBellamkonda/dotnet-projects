// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves what <c>AddOpsRotaPlusTelnyx</c> registers, with and without a service key.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusTelnyxRegistrationTests
{
	[Theory]
	[InlineData(null)]
	[InlineData("tenant")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusTelnyx_CalledTwice_RegistersOneResolvableServiceOfEachKind(string? serviceKey)
	{
		ServiceCollection services = new();
		services.AddOpsRotaPlusTelnyx(serviceKey);
		services.AddOpsRotaPlusTelnyx(serviceKey);
		services.Configure<OpsRotaPlusTelnyxOptions>(serviceKey ?? Options.DefaultName, static options =>
		{
			options.ApiKey = "placeholder-api-key";
			options.FromPhoneNumber = "+10000000000";
			options.ConnectionId = "placeholder-connection-id";
			options.WebhookUrl = "https://example.invalid/webhook";
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		AssertRegistration<IOpsRotaPlusSmsNotificationService>(services, provider, serviceKey);
		AssertRegistration<IOpsRotaPlusSmsStatusService>(services, provider, serviceKey);
		AssertRegistration<IOpsRotaPlusPhoneCallNotificationService>(services, provider, serviceKey);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("tenant")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusTelnyx_WhenAnotherSendServiceWasRegisteredFirst_RegistersNoStatusService(string? serviceKey)
	{
		ServiceCollection services = new();
		if (serviceKey is null)
		{
			services.AddSingleton<IOpsRotaPlusSmsNotificationService>(new OtherVendorSmsService());
		}
		else
		{
			services.AddKeyedSingleton<IOpsRotaPlusSmsNotificationService>(serviceKey, new OtherVendorSmsService());
		}

		services.AddOpsRotaPlusTelnyx(serviceKey);

		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(IOpsRotaPlusSmsStatusService));
	}

	/// <summary>A send service of another vendor, which has no status lookup.</summary>
	private sealed class OtherVendorSmsService : IOpsRotaPlusSmsNotificationService
	{
		public Task<string?> SendSmsAsync(string phoneNumber, string message, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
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
