// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves what <c>AddOpsRotaPlusTwilio</c> registers, with and without a service key, and where its REST client comes from.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusTwilioRegistrationTests
{
	[Theory]
	[InlineData(null, null)]
	[InlineData("tenant", null)]
	[InlineData(null, "rest")]
	[InlineData("tenant", "rest")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusTwilio_CalledTwice_RegistersOneResolvableServiceOfEachKind(string? serviceKey, string? twilioServiceKey)
	{
		int resolved = 0;
		ServiceCollection services = new();
		services.AddKeyedTransient<ITwilioRestClient>(twilioServiceKey, (_, _) =>
		{
			resolved++;
			return new TwilioRestClient("ACcallers", "placeholder-auth-token");
		});
		services.AddOpsRotaPlusTwilio(serviceKey, twilioServiceKey);
		services.AddOpsRotaPlusTwilio(serviceKey, twilioServiceKey);
		services.Configure<OpsRotaPlusTwilioOptions>(serviceKey ?? Options.DefaultName, static options =>
		{
			options.AccountSid = "ACplaceholder";
			options.AuthToken = "placeholder-auth-token";
			options.FromPhoneNumber = "+10000000000";
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		AssertRegistration<IOpsRotaPlusSmsNotificationService>(services, provider, serviceKey);
		AssertRegistration<IOpsRotaPlusSmsStatusService>(services, provider, serviceKey);
		AssertRegistration<IOpsRotaPlusPhoneCallNotificationService>(services, provider, serviceKey);

		ServiceDescriptor client = Assert.Single(services, static descriptor => descriptor.ServiceKey is OpsRotaPlusTwilioServiceCollectionExtensions.ClientKey);
		string accountSid = provider.GetRequiredKeyedService<ITwilioRestClient>(client.ServiceKey).AccountSid;

		// A client of the consumer's is taken only when it is named; an unkeyed one is left alone.
		Assert.Equal(twilioServiceKey is null ? "ACplaceholder" : "ACcallers", accountSid);
		Assert.Equal(twilioServiceKey is null ? 0 : 1, resolved);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("tenant")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusTwilio_WhenAnotherSendServiceWasRegisteredFirst_RegistersNoStatusService(string? serviceKey)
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

		services.AddOpsRotaPlusTwilio(serviceKey);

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
