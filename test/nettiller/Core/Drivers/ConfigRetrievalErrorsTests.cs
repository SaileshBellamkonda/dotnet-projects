// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the expression that recognizes a device's refusal of the command that displays a configuration.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigRetrievalErrorsTests
{
	/// <summary>
	/// Verifies the expression that recognizes a refused request for a configuration: it matches the refusals of the supported families and ordinary text does not match.
	/// </summary>
	[Theory]
	[InlineData("% Invalid input detected at '^' marker.", true)]
	[InlineData("% Incomplete command.", true)]
	[InlineData("% Ambiguous command: \"sh\"", true)]
	[InlineData("Command authorization failed.", true)]
	[InlineData("ERROR: % Invalid input detected", true)]
	[InlineData("Error: Unrecognized command found at '^' position.", true)]
	[InlineData("bash: show: command not found", true)]
	[InlineData("cat: /etc/x: Permission denied", true)]
	[InlineData("syntax error", true)]
	[InlineData("hostname router1", false)]
	[InlineData("interface GigabitEthernet0/0", false)]
	[InlineData("failover active", false)]
	[InlineData("snmp-server community invalid-input-filter RO", false)]
	public void ConfigRetrievalErrors_MatchesARefusalButNotAConfiguration(string line, bool expected)
	{
		// Arrange
		Regex pattern = new(ConfigRetrievalErrors.PATTERN, RegexOptions.IgnoreCase | RegexOptions.Multiline, TimeSpan.FromSeconds(2));

		// Act
		bool matched = pattern.IsMatch(line);

		// Assert
		Assert.Equal(expected, matched);
	}
}
