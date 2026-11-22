// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// The rule of the contract's validation against the rule Core applies to a configuration line.
/// </summary>
public sealed partial class NetTillerRequestChecksTests
{
	/// <summary>
	/// Verifies that the steps refuse exactly what Core refuses: for every character up to the end of the C1 controls, in the middle of a line, at its
	/// start, and as a trailing run, the rule of the contract's validation (which the steps apply to a configuration request) agrees with the one that
	/// Core applies to a configuration line (which raises <see cref="ArgumentException"/> before it writes anything). Core's answer is read through the public
	/// pre-flight of the driver, so the two rules cannot drift apart unseen (an <see cref="ArgumentException"/> from Core that still escaped would be a defect,
	/// <c>Unknown</c> in <see cref="NetTillerFailureMapper"/>, which is why the steps refuse first, with an <c>Unsupported</c> failure of their own).
	/// </summary>
	[Fact]
	public void RequireConfig_AgreesWithTheRuleCoreAppliesToAConfigurationLine()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("cisco_ios");

		for (int code = 0; code <= 0xA0; code++)
		{
			char character = (char)code;
			foreach (string line in (string[])[$"ab{character}cd", $"{character}abcd", $"abcd{character}", $"abcd{character}{character}", $"abcd{character}\r\n"])
			{
				// Act
				bool coreRefuses = Throws<ArgumentException>(() => driver.ThrowIfConfigWouldNotPersist("cisco_ios", [line], new ConfigOptions()));
				bool stepRefuses = Throws<StepFailureException>(() => NetTillerRequestValidation.RequireConfig(new DeviceConfigRequestV2([line]), maxCommands: new NetTillerStepOptions().MaxCommandsPerRequest));

				// Assert
				Assert.True(coreRefuses == stepRefuses, $"U+{code:X4} in '{line.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal)}': Core refuses {coreRefuses}, the steps refuse {stepRefuses}.");
			}
		}
	}
}
