// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// The driver contract suite, run for every platform of <see cref="AllDrivers.Registry"/>: each scenario against each of the 16 built-in platforms, with the harness of <see cref="BuiltInDriverHarness"/>.
/// </summary>
/// <remarks>
/// A built-in platform exercises every scenario: a scenario that the harness cannot exercise (it has no prompt sample or no scripted device) is a failure here, not a skip, because the built-in set has the data.
/// What only the built-in set has is checked beside it: that the platforms the suite enumerates are the ones the test kit plays, and that the engine reads each prompt sample as the suite does.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BuiltInDriverContractTests
{
	/// <summary>Gets every scenario of the suite for every built-in platform.</summary>
	/// <value>The platform name and the scenario name of each row.</value>
	public static TheoryData<string, string> Cases
	{
		get
		{
			TheoryData<string, string> cases = new();
			foreach (string platform in BuiltInDriverHarness.PlatformNamesOf(AllDrivers.Registry))
			{
				foreach (ContractScenario<IDriverContractHarness> scenario in DriverContractScenarios.All)
				{
					cases.Add(platform, scenario.Name);
				}
			}

			return cases;
		}
	}

	/// <summary>Gets the built-in platforms.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> Platforms => [.. BuiltInDriverHarness.PlatformNamesOf(AllDrivers.Registry)];

	/// <summary>
	/// Verifies that a scenario of the driver contract passes for a built-in platform.
	/// </summary>
	/// <param name="platform">The name of the platform.</param>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Cases))]
	public async Task Scenario_OfABuiltInPlatform_Passes(string platform, string scenario)
	{
		// Arrange
		await using BuiltInDriverHarness harness = BuiltInDriverHarness.For(AllDrivers.Registry, platform);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => DriverContractScenarios.Find(scenario).RunAsync(harness, TestSessions.Token));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that the suite runs for the 16 platforms the keys of the default registry stand for: the 15 that can be recognized and the generic one.
	/// </summary>
	[Fact]
	public void Platforms_OfTheSuite_AreTheSixteenBuiltInPlatforms()
	{
		// Assert
		Assert.Equal(
			["arista_eos", "cisco_asa", "cisco_ios", "cisco_nxos", "cisco_xr", "fortinet", "frr", "generic", "huawei", "huawei_vrpv8", "juniper_junos", "linux", "mikrotik_routeros", "nokia_srl", "paloalto_panos", "vyos"],
			BuiltInDriverHarness.PlatformNamesOf(AllDrivers.Registry));
	}

	/// <summary>
	/// Verifies that the platforms the suite runs for are the platforms the test kit plays with a transcript simulator, so a platform cannot join the registry without one.
	/// </summary>
	[Fact]
	public void Platforms_OfTheSuite_AreThePrimaryScenariosOfTheTestKitCatalogue()
	{
		// Act
		string[] played = [.. DeviceScenarios.All.Where(static scenario => scenario.IsPrimary).Select(static scenario => scenario.DeviceType).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(played, BuiltInDriverHarness.PlatformNamesOf(AllDrivers.Registry));
	}

	/// <summary>
	/// Verifies that every built-in harness has data for every scenario: prompt samples of the user mode and of every mode rule of the descriptor, and a scripted device for each of the device types of the budget table.
	/// </summary>
	/// <param name="platform">The name of the platform.</param>
	[Theory]
	[MemberData(nameof(Platforms))]
	public void Harness_OfABuiltInPlatform_HasPromptSamplesForEveryModeAndAScriptedDevice(string platform)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(platform);
		BuiltInDriverHarness harness = BuiltInDriverHarness.For(AllDrivers.Registry, platform);

		// Act
		PlatformMode[] sampled = [.. harness.PromptSamples.Where(static sample => sample.IsPrompt).Select(static sample => sample.Mode!.Value).Distinct()];
		PlatformMode[] ruled = [.. harness.Descriptor.Prompt.Modes.Select(static rule => rule.Mode).Distinct()];

		// Assert
		Assert.Contains(harness.PromptSamples, static sample => !sample.IsPrompt);
		Assert.All(ruled, mode => Assert.Contains(mode, sampled));
		Assert.NotEmpty(harness.SetupSamples);
	}

	/// <summary>
	/// Verifies that the engine reads each prompt sample the way the suite does: the pattern it recognizes a prompt with matches exactly the samples that are prompts, and the mode it records for a prompt is the
	/// mode the sample states. The scenario of the suite is built from the public data of the descriptor, so this is what ties it to the engine.
	/// </summary>
	/// <param name="platform">The name of the platform.</param>
	[Theory]
	[MemberData(nameof(Platforms))]
	public void PromptSamples_OfABuiltInPlatform_AreReadByTheEngineAsTheSuiteReadsThem(string platform)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(platform);
		BuiltInDriverHarness harness = BuiltInDriverHarness.For(AllDrivers.Registry, platform);
		PlatformDescriptor descriptor = harness.Descriptor;
		PatternCache patterns = new();
		Regex recognizer = patterns.Get(PromptState.PatternOf(descriptor.Prompt), descriptor.Prompt.PatternOptions);

		// Act / Assert
		Assert.NotEmpty(harness.PromptSamples);
		foreach (DriverPromptSample sample in harness.PromptSamples)
		{
			Assert.Equal(sample.IsPrompt, recognizer.IsMatch(sample.Text));
			if (sample is { IsPrompt: true, Mode: { } mode })
			{
				PromptState state = new(descriptor, patterns);
				state.Observe(sample.Text);
				Assert.Equal(mode, state.Mode);
			}
		}
	}
}
