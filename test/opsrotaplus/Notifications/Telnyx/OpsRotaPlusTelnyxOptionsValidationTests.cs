// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves registering the Telnyx adapter makes its required options settings enforce themselves: options that were
/// never configured are rejected when they are read, instead of surfacing later as a missing credential.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusTelnyxOptionsValidationTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusTelnyx_WithUnconfiguredOptions_RejectsTheDefaultOptionsWhenTheyAreRead()
	{
		ServiceCollection services = new();
		services.AddOptions();
		services.AddOpsRotaPlusTelnyx();
		using ServiceProvider provider = services.BuildServiceProvider();
		IOptionsMonitor<OpsRotaPlusTelnyxOptions> monitor = provider.GetRequiredService<IOptionsMonitor<OpsRotaPlusTelnyxOptions>>();

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => monitor.CurrentValue);

		Assert.Contains("ApiKey", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusTelnyx_WithAServiceKeyAndUnconfiguredOptions_RejectsTheKeyedOptionsWhenTheyAreRead()
	{
		ServiceCollection services = new();
		services.AddOptions();
		services.AddOpsRotaPlusTelnyx("tenant-a");
		using ServiceProvider provider = services.BuildServiceProvider();
		IOptionsMonitor<OpsRotaPlusTelnyxOptions> monitor = provider.GetRequiredService<IOptionsMonitor<OpsRotaPlusTelnyxOptions>>();

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => monitor.Get("tenant-a"));

		Assert.Contains("ApiKey", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusTelnyx_WithConfiguredOptions_ReturnsThemWithoutFailing()
	{
		ServiceCollection services = new();
		services.AddOptions();
		services.Configure<OpsRotaPlusTelnyxOptions>(options =>
		{
			options.ApiKey = "configured";
			options.FromPhoneNumber = "configured";
			options.ConnectionId = "configured";
			options.WebhookUrl = "configured";
		});
		services.AddOpsRotaPlusTelnyx();
		using ServiceProvider provider = services.BuildServiceProvider();
		IOptionsMonitor<OpsRotaPlusTelnyxOptions> monitor = provider.GetRequiredService<IOptionsMonitor<OpsRotaPlusTelnyxOptions>>();

		OpsRotaPlusTelnyxOptions resolved = monitor.CurrentValue;

		Assert.NotNull(resolved.ApiKey);
	}
}
