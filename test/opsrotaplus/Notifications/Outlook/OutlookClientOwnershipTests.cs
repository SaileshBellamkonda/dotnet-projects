// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Graph;

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves the Outlook registration keeps one <see cref="GraphServiceClient"/> for each key, owned by the container.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OutlookClientOwnershipTests
{
	[Theory]
	[InlineData(null)]
	[InlineData("tenant")]
	public void ResolvingTheService_UsesTheRegisteredClient(string? serviceKey)
	{
		ServiceCollection services = new();
		services.AddOpsRotaPlusOutlook(serviceKey);
		services.Configure<OpsRotaPlusOutlookOptions>(serviceKey ?? Options.DefaultName, static options =>
		{
			options.TenantId = "00000000-0000-0000-0000-000000000000";
			options.ClientId = "placeholder-client-id";
			options.ClientSecret = "placeholder-client-secret";
			options.SenderUserPrincipalName = "oncall@example.test";
		});
		ServiceDescriptor registration = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(GraphServiceClient));
		using ServiceProvider provider = services.BuildServiceProvider();

		_ = provider.GetRequiredKeyedService<IOpsRotaPlusEmailNotificationService>(serviceKey);

		Assert.Equal(new OpsRotaPlusOutlookServiceCollectionExtensions.ClientKey(serviceKey), registration.ServiceKey);
		Assert.Equal(ServiceLifetime.Singleton, registration.Lifetime);
		Assert.NotNull(registration.KeyedImplementationFactory);
		Assert.Null(provider.GetService<GraphServiceClient>());
	}
}
