// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves registering the AzureNotificationHubs adapter makes its required options settings enforce themselves: options that were
/// never configured are rejected when they are read, instead of surfacing later as a missing credential.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusAzureNotificationHubsOptionsValidationTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusAzureNotificationHubs_WithUnconfiguredOptions_RejectsTheDefaultOptionsWhenTheyAreRead()
	{
		ServiceCollection services = new();
		services.AddOptions();
		services.AddOpsRotaPlusAzureNotificationHubs();
		using ServiceProvider provider = services.BuildServiceProvider();
		IOptionsMonitor<OpsRotaPlusAzureNotificationHubsOptions> monitor = provider.GetRequiredService<IOptionsMonitor<OpsRotaPlusAzureNotificationHubsOptions>>();

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => monitor.CurrentValue);

		Assert.Contains("ConnectionString", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusAzureNotificationHubs_WithAServiceKeyAndUnconfiguredOptions_RejectsTheKeyedOptionsWhenTheyAreRead()
	{
		ServiceCollection services = new();
		services.AddOptions();
		services.AddOpsRotaPlusAzureNotificationHubs("tenant-a");
		using ServiceProvider provider = services.BuildServiceProvider();
		IOptionsMonitor<OpsRotaPlusAzureNotificationHubsOptions> monitor = provider.GetRequiredService<IOptionsMonitor<OpsRotaPlusAzureNotificationHubsOptions>>();

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => monitor.Get("tenant-a"));

		Assert.Contains("ConnectionString", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusAzureNotificationHubs_WithConfiguredOptions_ReturnsThemWithoutFailing()
	{
		ServiceCollection services = new();
		services.AddOptions();
		services.Configure<OpsRotaPlusAzureNotificationHubsOptions>(options =>
		{
			options.ConnectionString = "configured";
			options.HubName = "configured";
		});
		services.AddOpsRotaPlusAzureNotificationHubs();
		using ServiceProvider provider = services.BuildServiceProvider();
		IOptionsMonitor<OpsRotaPlusAzureNotificationHubsOptions> monitor = provider.GetRequiredService<IOptionsMonitor<OpsRotaPlusAzureNotificationHubsOptions>>();

		OpsRotaPlusAzureNotificationHubsOptions resolved = monitor.CurrentValue;

		Assert.NotNull(resolved.ConnectionString);
	}
}
