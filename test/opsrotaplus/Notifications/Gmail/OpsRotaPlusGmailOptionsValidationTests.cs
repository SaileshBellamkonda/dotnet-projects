// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves registering the Gmail adapter makes its required options settings enforce themselves: options that were
/// never configured are rejected when they are read, instead of surfacing later as a missing credential.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusGmailOptionsValidationTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusGmail_WithUnconfiguredOptions_RejectsTheDefaultOptionsWhenTheyAreRead()
	{
		ServiceCollection services = new();
		services.AddOptions();
		services.AddOpsRotaPlusGmail();
		using ServiceProvider provider = services.BuildServiceProvider();
		IOptionsMonitor<OpsRotaPlusGmailOptions> monitor = provider.GetRequiredService<IOptionsMonitor<OpsRotaPlusGmailOptions>>();

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => monitor.CurrentValue);

		Assert.Contains("ServiceAccountEmail", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusGmail_WithAServiceKeyAndUnconfiguredOptions_RejectsTheKeyedOptionsWhenTheyAreRead()
	{
		ServiceCollection services = new();
		services.AddOptions();
		services.AddOpsRotaPlusGmail("tenant-a");
		using ServiceProvider provider = services.BuildServiceProvider();
		IOptionsMonitor<OpsRotaPlusGmailOptions> monitor = provider.GetRequiredService<IOptionsMonitor<OpsRotaPlusGmailOptions>>();

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => monitor.Get("tenant-a"));

		Assert.Contains("ServiceAccountEmail", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusGmail_WithConfiguredOptions_ReturnsThemWithoutFailing()
	{
		ServiceCollection services = new();
		services.AddOptions();
		services.Configure<OpsRotaPlusGmailOptions>(options =>
		{
			options.ServiceAccountEmail = "configured";
			options.PrivateKey = "configured";
			options.SenderEmail = "ops@example.com";
		});
		services.AddOpsRotaPlusGmail();
		using ServiceProvider provider = services.BuildServiceProvider();
		IOptionsMonitor<OpsRotaPlusGmailOptions> monitor = provider.GetRequiredService<IOptionsMonitor<OpsRotaPlusGmailOptions>>();

		OpsRotaPlusGmailOptions resolved = monitor.CurrentValue;

		Assert.NotNull(resolved.ServiceAccountEmail);
	}
}
