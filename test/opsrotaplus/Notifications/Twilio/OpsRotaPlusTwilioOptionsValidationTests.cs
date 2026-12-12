// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves registering the Twilio adapter makes its required options settings enforce themselves: options that were
/// never configured are rejected when they are read, instead of surfacing later as a missing credential.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusTwilioOptionsValidationTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusTwilio_WithUnconfiguredOptions_RejectsTheDefaultOptionsWhenTheyAreRead()
	{
		ServiceCollection services = new();
		services.AddOptions();
		services.AddOpsRotaPlusTwilio();
		using ServiceProvider provider = services.BuildServiceProvider();
		IOptionsMonitor<OpsRotaPlusTwilioOptions> monitor = provider.GetRequiredService<IOptionsMonitor<OpsRotaPlusTwilioOptions>>();

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => monitor.CurrentValue);

		Assert.Contains("AccountSid", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusTwilio_WithAServiceKeyAndUnconfiguredOptions_RejectsTheKeyedOptionsWhenTheyAreRead()
	{
		ServiceCollection services = new();
		services.AddOptions();
		services.AddOpsRotaPlusTwilio("tenant-a");
		using ServiceProvider provider = services.BuildServiceProvider();
		IOptionsMonitor<OpsRotaPlusTwilioOptions> monitor = provider.GetRequiredService<IOptionsMonitor<OpsRotaPlusTwilioOptions>>();

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => monitor.Get("tenant-a"));

		Assert.Contains("AccountSid", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusTwilio_WithAClientOfTheCallers_RequiresOnlyTheSenderNumber()
	{
		ServiceCollection services = new();
		services.AddOptions();
		services.Configure<OpsRotaPlusTwilioOptions>(static options => options.FromPhoneNumber = "configured");
		services.AddOpsRotaPlusTwilio(twilioServiceKey: "rest");
		using ServiceProvider provider = services.BuildServiceProvider();

		OpsRotaPlusTwilioOptions resolved = provider.GetRequiredService<IOptionsMonitor<OpsRotaPlusTwilioOptions>>().CurrentValue;

		Assert.Null(resolved.AccountSid);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusTwilio_WithConfiguredOptions_ReturnsThemWithoutFailing()
	{
		ServiceCollection services = new();
		services.AddOptions();
		services.Configure<OpsRotaPlusTwilioOptions>(options =>
		{
			options.AccountSid = "configured";
			options.AuthToken = "configured";
			options.FromPhoneNumber = "configured";
		});
		services.AddOpsRotaPlusTwilio();
		using ServiceProvider provider = services.BuildServiceProvider();
		IOptionsMonitor<OpsRotaPlusTwilioOptions> monitor = provider.GetRequiredService<IOptionsMonitor<OpsRotaPlusTwilioOptions>>();

		OpsRotaPlusTwilioOptions resolved = monitor.CurrentValue;

		Assert.NotNull(resolved.AccountSid);
	}
}
