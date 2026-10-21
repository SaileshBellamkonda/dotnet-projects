// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves registering the Sinch adapter makes its required options settings enforce themselves: options that were
/// never configured are rejected when they are read, instead of surfacing later as a missing credential.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusSinchOptionsValidationTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusSinch_WithUnconfiguredOptions_RejectsTheDefaultOptionsWhenTheyAreRead()
	{
		ServiceCollection services = new();
		services.AddOptions();
		services.AddOpsRotaPlusSinch();
		using ServiceProvider provider = services.BuildServiceProvider();
		IOptionsMonitor<OpsRotaPlusSinchOptions> monitor = provider.GetRequiredService<IOptionsMonitor<OpsRotaPlusSinchOptions>>();

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => monitor.CurrentValue);

		Assert.Contains("ProjectId", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusSinch_WithAServiceKeyAndUnconfiguredOptions_RejectsTheKeyedOptionsWhenTheyAreRead()
	{
		ServiceCollection services = new();
		services.AddOptions();
		services.AddOpsRotaPlusSinch("tenant-a");
		using ServiceProvider provider = services.BuildServiceProvider();
		IOptionsMonitor<OpsRotaPlusSinchOptions> monitor = provider.GetRequiredService<IOptionsMonitor<OpsRotaPlusSinchOptions>>();

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => monitor.Get("tenant-a"));

		Assert.Contains("ProjectId", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddOpsRotaPlusSinch_WithConfiguredOptions_ReturnsThemWithoutFailing()
	{
		ServiceCollection services = new();
		services.AddOptions();
		services.Configure<OpsRotaPlusSinchOptions>(options =>
		{
			options.ProjectId = "configured";
			options.KeyId = "configured";
			options.KeySecret = "configured";
			options.ApplicationKey = "configured";
			options.ApplicationSecret = "configured";
			options.FromPhoneNumber = "configured";
		});
		services.AddOpsRotaPlusSinch();
		using ServiceProvider provider = services.BuildServiceProvider();
		IOptionsMonitor<OpsRotaPlusSinchOptions> monitor = provider.GetRequiredService<IOptionsMonitor<OpsRotaPlusSinchOptions>>();

		OpsRotaPlusSinchOptions resolved = monitor.CurrentValue;

		Assert.NotNull(resolved.ProjectId);
	}
}
