// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves registering the Teams adapter makes its required options settings enforce themselves: options that were
/// never configured are rejected when they are read, instead of surfacing later as a missing credential.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusTeamsOptionsValidationTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusTeams_WithUnconfiguredOptions_RejectsTheDefaultOptionsWhenTheyAreRead()
	{
		ServiceCollection services = new();
		services.AddOptions();
		services.AddOpsRotaPlusTeams();
		using ServiceProvider provider = services.BuildServiceProvider();
		IOptionsMonitor<OpsRotaPlusTeamsOptions> monitor = provider.GetRequiredService<IOptionsMonitor<OpsRotaPlusTeamsOptions>>();

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => monitor.CurrentValue);

		Assert.Contains("ChannelWebhookUrls", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusTeams_WithAServiceKeyAndUnconfiguredOptions_RejectsTheKeyedOptionsWhenTheyAreRead()
	{
		ServiceCollection services = new();
		services.AddOptions();
		services.AddOpsRotaPlusTeams("tenant-a");
		using ServiceProvider provider = services.BuildServiceProvider();
		IOptionsMonitor<OpsRotaPlusTeamsOptions> monitor = provider.GetRequiredService<IOptionsMonitor<OpsRotaPlusTeamsOptions>>();

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => monitor.Get("tenant-a"));

		Assert.Contains("ChannelWebhookUrls", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusTeams_WithConfiguredOptions_ReturnsThemWithoutFailing()
	{
		ServiceCollection services = new();
		services.AddOptions();
		services.Configure<OpsRotaPlusTeamsOptions>(options =>
		{
			options.ChannelWebhookUrls = new Dictionary<string, string> { ["ops"] = "https://example.com/hook" };
		});
		services.AddOpsRotaPlusTeams();
		using ServiceProvider provider = services.BuildServiceProvider();
		IOptionsMonitor<OpsRotaPlusTeamsOptions> monitor = provider.GetRequiredService<IOptionsMonitor<OpsRotaPlusTeamsOptions>>();

		OpsRotaPlusTeamsOptions resolved = monitor.CurrentValue;

		Assert.NotNull(resolved.ChannelWebhookUrls);
	}
}
