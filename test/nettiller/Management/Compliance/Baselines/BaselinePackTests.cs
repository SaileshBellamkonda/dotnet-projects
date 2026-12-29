// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.NetTiller.Management.Compliance.Baselines;

/// <summary>
/// Tests of the registration of the shipped rules, and of what every one of them has to say about itself.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class BaselinePackTests
{
	private static readonly string[] _platforms = ["arista_eos", "cisco_ios", "cisco_xe", "vyos"];

	[Fact]
	public void AddBaselineRules_RegistersEveryShippedPack()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().AddBaselineRules();
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal(
			ShippedPacks.Load().Select(static pack => (pack.Id, pack.Sha256)).Order(),
			provider.GetKeyedServices<ComplianceRulePack>(null).Select(static pack => (pack.Id, pack.Sha256)).Order());
	}

	[Fact]
	public void AddBaselineRules_ASecondCall_RegistersNothingMore()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().AddBaselineRules().AddBaselineRules();
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal(ShippedPacks.Load().Count, provider.GetKeyedServices<ComplianceRulePack>(null).Count());
	}

	[Fact]
	public void AddBaselineRules_OfANamedContainer_RegistersThereOnly()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller(static _ => { }, "lab").AddBaselineRules();
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.NotEmpty(provider.GetKeyedServices<ComplianceRulePack>("lab"));
		Assert.Empty(provider.GetKeyedServices<ComplianceRulePack>(null));
	}

	[Fact]
	public void AddBaselineRules_WithoutABuilder_Throws() =>
		_ = Assert.Throws<ArgumentNullException>(static () => BaselineRulesBuilderExtensions.AddBaselineRules(null!));

	/// <summary>The rules are own wording: they name no published benchmark, and the references of a rule are for the user to fill.</summary>
	[Fact]
	public void ShippedRules_NameNoBenchmarkAndNoReference()
	{
		foreach (ComplianceRule rule in ShippedPacks.Load().SelectMany(static pack => pack.Rules))
		{
			Assert.Empty(rule.References);
			Assert.DoesNotMatch(Benchmark(), rule.Id + " " + rule.Title + " " + rule.Remediation);
		}
	}

	// No rule was run against a device, and a report shows the title of every result, a pass included.
	[Fact]
	public void ShippedRules_SayThatTheyWereNotCheckedOnADevice() =>
		Assert.All(
			ShippedPacks.Load().SelectMany(static pack => pack.Rules),
			static rule => Assert.EndsWith(" (not checked on a real device)", rule.Title, StringComparison.Ordinal));

	// A rule without a device type would be asked of every platform, whose lines it was not written for.
	[Fact]
	public void ShippedRules_NameTheirPlatforms()
	{
		foreach (ComplianceRule rule in ShippedPacks.Load().SelectMany(static pack => pack.Rules))
		{
			IReadOnlyList<string> types = rule.AppliesTo.DeviceTypes;
			Assert.NotEmpty(types);
			Assert.Subset(_platforms.ToHashSet(StringComparer.Ordinal), types.ToHashSet(StringComparer.Ordinal));
			Assert.Equal(types.Contains("cisco_ios", StringComparer.Ordinal), types.Contains("cisco_xe", StringComparer.Ordinal));
		}
	}

	[GeneratedRegex(@"\b(?:CIS|STIG|DISA)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex Benchmark();
}
