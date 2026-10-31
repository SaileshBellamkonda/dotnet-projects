// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>
/// Tests of the description of the Fortinet platform and of the error pattern its driver gives: a firewall without modes, commit or save, whose rejected lines print a few fixed texts.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class FortinetPlatformTests
{
	private static readonly TimeSpan _matchTimeout = TimeSpan.FromSeconds(1);

	/// <summary>
	/// Verifies that the description validates clean.
	/// </summary>
	[Fact]
	public void Descriptor_OfTheFortinetPlatform_ValidatesWithNoViolation()
	{
		// Arrange
		PlatformDescriptor fortinet = FortinetPlatform.Descriptor;

		// Act
		IReadOnlyList<PlatformViolation> violations = fortinet.Validate();

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies what the engine relies on: the prompt ends in <c>#</c> or <c>$</c>, there is no enable mode, configuration mode, save, commit model, or error pattern as data, and the session leaves with <c>exit</c>.
	/// </summary>
	[Fact]
	public void Descriptor_OfTheFortinetPlatform_DescribesAFirewallWithoutModes()
	{
		// Arrange
		PlatformDescriptor fortinet = FortinetPlatform.Descriptor;

		// Act
		// Assert
		Assert.Equal("fortinet", fortinet.Name);
		Assert.Equal(["#", "$"], fortinet.Prompt.Terminators);
		Assert.Equal("exit", fortinet.Terminal.LogoutCommand);
		Assert.Null(fortinet.Enable);
		Assert.Null(fortinet.Config);
		Assert.Null(fortinet.Save);
		Assert.Equal(CommitModel.None, fortinet.Commit.Model);
		Assert.Empty(fortinet.Setup);
		Assert.Empty(fortinet.ErrorPatterns);
	}

	/// <summary>
	/// Verifies that the default error pattern matches the three texts a rejected line prints, at the start of a line and after white space, and nothing that only starts like them.
	/// </summary>
	/// <param name="text">The reply.</param>
	/// <param name="expected">Whether the pattern matches it.</param>
	[Theory]
	[InlineData("command parse error before 'abort'\r\n", true)]
	[InlineData("Command fail. Return code -61\r\n", true)]
	[InlineData("Unknown action 0\r\n", true)]
	[InlineData("  Command fail. Return code 1\r\n", true)]
	[InlineData("Command\tfail. Return code 2\r\n", true)]
	[InlineData("command  parse\terror before 'x'\r\n", true)]
	[InlineData("Unknown \taction 3\r\n", true)]
	[InlineData("set alias x\r\ncommand parse error before 'bogus'\r\n", true)]
	[InlineData("Command failover is enabled\r\n", false)]
	[InlineData("command parse errors\r\n", false)]
	[InlineData("the command parse error was printed\r\n", false)]
	[InlineData("set output standard\r\n", false)]
	[InlineData("FGT-01 (port1) # \r\n", false)]
	public void DefaultErrorPattern_WithAReply_MatchesOnlyTheRejectionTexts(string text, bool expected)
	{
		// Arrange
		FortinetDriver driver = new();
		Regex pattern = new(driver.DefaultErrorPattern, RegexOptions.Multiline, _matchTimeout);

		// Act
		bool matched = pattern.IsMatch(text);

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies that only the running configuration can be displayed.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <param name="expected">The command, or <see langword="null"/> for a source the platform does not have.</param>
	[Theory]
	[InlineData(ConfigSource.Running, "show full-configuration")]
	[InlineData(ConfigSource.Startup, null)]
	public void GetConfigCommand_WithASource_NamesTheCommandOnlyForTheRunningConfiguration(ConfigSource source, string? expected)
	{
		// Arrange
		FortinetDriver driver = new();

		// Act
		string? command = driver.GetConfigCommand(source);

		// Assert
		Assert.Equal(expected, command);
	}
}
