// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves what <c>AddOpsRotaPlusVonage</c> registers, with and without a service key.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusVonageRegistrationTests
{
	[Theory]
	[InlineData(null)]
	[InlineData("tenant")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusVonage_CalledTwice_RegistersOneResolvableServiceOfEachKind(string? serviceKey)
	{
		ServiceCollection services = new();
		services.AddOpsRotaPlusVonage(serviceKey);
		services.AddOpsRotaPlusVonage(serviceKey);
		services.Configure<OpsRotaPlusVonageOptions>(serviceKey ?? Options.DefaultName, static options =>
		{
			options.ApiKey = "placeholder-api-key";
			options.ApiSecret = "placeholder-api-secret";
			options.ApplicationId = "00000000-0000-0000-0000-000000000000";
			options.ApplicationPrivateKey = "placeholder-private-key";
			options.FromPhoneNumber = "+10000000000";
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		AssertRegistration<IOpsRotaPlusSmsNotificationService>(services, provider, serviceKey);
		AssertRegistration<IOpsRotaPlusPhoneCallNotificationService>(services, provider, serviceKey);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("tenant")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusVonage_DoesNotRegisterAnSmsStatusService_BecauseVonageReportsDeliveryOnlyByWebhook(string? serviceKey)
	{
		ServiceCollection services = new();
		services.AddOpsRotaPlusVonage(serviceKey);
		services.Configure<OpsRotaPlusVonageOptions>(serviceKey ?? Options.DefaultName, static options =>
		{
			options.ApiKey = "placeholder-api-key";
			options.ApiSecret = "placeholder-api-secret";
			options.ApplicationId = "00000000-0000-0000-0000-000000000000";
			options.ApplicationPrivateKey = "placeholder-private-key";
			options.FromPhoneNumber = "+10000000000";
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(IOpsRotaPlusSmsStatusService));
		Assert.Null(provider.GetKeyedService<IOpsRotaPlusSmsStatusService>(serviceKey));
		Assert.False(provider.GetRequiredKeyedService<IOpsRotaPlusSmsNotificationService>(serviceKey) is IOpsRotaPlusSmsStatusService);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheSmsSendContract_HasNoStatusMember()
	{
		Assert.Null(typeof(IOpsRotaPlusSmsNotificationService).GetMethod("GetSmsStatusAsync"));
		Assert.NotNull(typeof(IOpsRotaPlusSmsStatusService).GetMethod("GetSmsStatusAsync"));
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
