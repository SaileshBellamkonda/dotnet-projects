// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the description of Cisco IOS, the driver made of it, and its place in the default registry.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoIosPlatformTests
{
	/// <summary>
	/// Verifies that the description has no validation problem and carries the names of the family.
	/// </summary>
	[Fact]
	public void Descriptor_ValidatesAndNamesTheFamily()
	{
		// Arrange
		PlatformDescriptor ios = CiscoIosPlatform.Descriptor;

		// Act
		IReadOnlyList<PlatformViolation> violations = ios.Validate();

		// Assert
		Assert.Empty(violations);
		Assert.Equal("cisco_ios", ios.Name);
		Assert.Equal(["cisco_xe", "cisco_ioswlc"], ios.Aliases);
		Assert.Equal("cisco_ios", ios.FileTransferPlatform);
		Assert.Null(ios.TemplatePlatform);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog], ios.AcceptedLogins);
		Assert.Equivalent(new DialogLoginSpec { NoPasswordPattern = "password required, but none set" }, ios.DialogLogin);
	}

	/// <summary>
	/// Verifies that the question of the copy form of the save is recognised with the file name in brackets and only at the end of the text.
	/// </summary>
	[Theory]
	[InlineData("Destination filename [startup-config]? ", true)]
	[InlineData("copy running-config startup-config\r\nDestination filename [startup-config]?", true)]
	[InlineData("Destination filename [flash:config.text]? ", true)]
	[InlineData("Destination filename [startup-config]? y\r\nBuilding configuration...", false)]
	[InlineData("Destination filename is required", false)]
	public void Descriptor_RecognisesTheDestinationQuestion(string text, bool expected)
	{
		// Arrange
		SaveSpec save = CiscoIosPlatform.Descriptor.Save!;

		// Act
		bool matched = Regex.IsMatch(text, save.ConfirmPattern!, save.ConfirmPatternOptions, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies that the template platform of a session is the device type as it is, so the templates of IOS XE and of the wireless controller are chosen by their own names.
	/// </summary>
	[Theory]
	[InlineData("cisco_ios", "cisco_ios")]
	[InlineData("cisco_xe", "cisco_xe")]
	[InlineData("cisco_ioswlc", "cisco_ioswlc")]
	public void Driver_ChoosesTheTemplatePlatformFromTheDeviceType(string deviceType, string expected)
	{
		// Arrange
		CiscoIosDriver driver = new();

		// Act
		string platform = driver.GetTemplatePlatform(deviceType);

		// Assert
		Assert.Equal(expected, platform);
	}

	/// <summary>
	/// Verifies that the shared description sets no template platform of its own, so that IOS XE and the wireless controller are named by their device types, and that it lists the IOS templates
	/// as the platform to try after the own one.
	/// </summary>
	[Fact]
	public void Descriptor_SetsNoTemplatePlatformAndFallsBackToTheIosTemplates()
	{
		// Arrange
		PlatformDescriptor ios = CiscoIosPlatform.Descriptor;

		// Act
		string? templatePlatform = ios.TemplatePlatform;
		IReadOnlyList<string> fallbacks = ios.TemplateFallbackPlatforms;

		// Assert
		Assert.Null(templatePlatform);
		Assert.Equal(["cisco_ios"], fallbacks);
	}

	/// <summary>
	/// Verifies the capabilities the engine reads from the driver: enable and configuration modes, no commit model, and the error pattern of the family.
	/// </summary>
	[Fact]
	public void Driver_ReadsItsCapabilitiesFromTheDescriptor()
	{
		// Arrange
		CiscoIosDriver driver = new();

		// Act
		// Assert
		Assert.True(driver.SupportsEnableMode);
		Assert.True(driver.SupportsConfigMode);
		Assert.False(driver.SupportsCommit);
		Assert.False(driver.RequiresCommitToPersist);
		Assert.False(driver.DiscardsUncommittedOnExit);
		Assert.False(driver.SupportsCandidateDiscard);
		Assert.Matches(driver.DefaultErrorPattern, "% Invalid input detected at '^' marker.");
		Assert.DoesNotMatch(driver.DefaultErrorPattern, "%LINK-3-UPDOWN: Interface Gi0/1, changed state to up");
	}

	/// <summary>
	/// Verifies the commands that display the configuration through the driver.
	/// </summary>
	[Theory]
	[InlineData(ConfigSource.Running, "show running-config")]
	[InlineData(ConfigSource.Startup, "show startup-config")]
	public void Driver_NamesTheConfigCommands(ConfigSource source, string? expected)
	{
		// Arrange
		CiscoIosDriver driver = new();

		// Act
		string? command = driver.GetConfigCommand(source);

		// Assert
		Assert.Equal(expected, command);
	}
}
