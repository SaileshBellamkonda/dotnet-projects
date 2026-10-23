// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of the removal of a volatile-line rule that is not limited to a device type: it is found without a device type, it stops dropping its line for every device type, and removing it again is information.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigGlobalVolatileRuleRemovalTests
{
	private const string STAMP_PATTERN = @"^! stamp \d+$";

	private const string OTHER_PATTERN = @"^! other \d+$";

	/// <summary>
	/// Verifies that removing a rule without a device type stops it from dropping its line for every device type, whatever evidence the removing call carries, and that a rule added next to it stays.
	/// </summary>
	[Fact]
	public void RemoveVolatileLineRule_WithoutADeviceType_StopsTheRuleForEveryDeviceType()
	{
		// Arrange
		VolatileLineRule stamp = new(STAMP_PATTERN, DeviceType: null, Evidence: "The device prints a stamp that changes on every read.");
		VolatileLineRule other = new(OTHER_PATTERN);
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureConfigRules(rules => rules.AddVolatileLineRule(stamp).AddVolatileLineRule(other));

		// Act
		_ = services.AddNetTiller().ConfigureConfigRules(rules => rules.RemoveVolatileLineRule(new VolatileLineRule(STAMP_PATTERN, DeviceType: null, Evidence: "Another text.")));
		using ServiceProvider provider = services.BuildServiceProvider();
		ConfigNormalizer normalizer = provider.GetRequiredService<ConfigNormalizer>();

		// Assert
		VolatileLineRule kept = Assert.Single(provider.GetRequiredService<ConfigRuleRegistry>().VolatileRules);
		Assert.Equal(OTHER_PATTERN, kept.Pattern);
		Assert.Null(kept.DeviceType);
		Assert.False(normalizer.IsVolatileLine("! stamp 12"));
		Assert.False(normalizer.IsVolatileLine("! stamp 12", "cisco_ios"));
		Assert.True(normalizer.IsVolatileLine("! other 12"));
		Assert.True(normalizer.IsVolatileLine("! other 12", "acme_os"));
	}

	/// <summary>
	/// Verifies that a rule without a device type is not the rule of the same pattern for a device type: removing the one leaves the other, and a removal of a rule that is not there is information, not a problem.
	/// </summary>
	[Fact]
	public void RemoveVolatileLineRule_WithoutADeviceType_LeavesTheRuleOfADeviceTypeAndReportsInformationForAbsentRule()
	{
		// Arrange
		VolatileLineRule limited = new(STAMP_PATTERN, "acme_os");
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureConfigRules(rules => rules.AddVolatileLineRule(limited));

		// Act
		_ = services.AddNetTiller().ConfigureConfigRules(rules => rules.RemoveVolatileLineRule(new VolatileLineRule(STAMP_PATTERN)));
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		ConfigNormalizer normalizer = provider.GetRequiredService<ConfigNormalizer>();

		// Assert
		VolatileLineRule kept = Assert.Single(provider.GetRequiredService<ConfigRuleRegistry>().VolatileRules);
		Assert.Equal("acme_os", kept.DeviceType);
		Assert.True(normalizer.IsVolatileLine("! stamp 12", "acme_os"));
		Assert.False(normalizer.IsVolatileLine("! stamp 12", "cisco_ios"));
		Assert.Single(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Information && finding.Key.StartsWith("volatile-line.", StringComparison.Ordinal));
		Assert.Single(catalog.Effective, static record => record.Seam == FeatureSeams.CONFIG_RULE && record.Key.StartsWith("volatile-line.", StringComparison.Ordinal));
	}
}
