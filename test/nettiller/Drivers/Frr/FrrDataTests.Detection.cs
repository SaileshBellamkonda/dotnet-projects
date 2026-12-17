// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Frr;

public sealed partial class FrrDataTests
{
	/// <summary>
	/// Verifies the fingerprints of the platform with fixed literals: the greeting that the routing shell prints at login, read from the login text with the default options, and the product line of <c>show version</c>, read line by line without regard to letter case, both at the
	/// priority of a fingerprint that only the platform prints.
	/// </summary>
	[Fact]
	public void Detection_OfThePlatform_HoldsTheGreetingAndTheProductLineAtTheSpecificPriority()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddFrrDriver());

		// Act
		bool described = registry.TryGetPlatform(KEY, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		Assert.Equal(2, platform!.Detection.Count);

		DetectionSignature greeting = platform.Detection[0];
		Assert.Equal(DetectionSource.LoginText, greeting.Source);
		Assert.Equal(string.Empty, greeting.Command);
		Assert.Equal("Hello, this is FRRouting", greeting.Pattern);
		Assert.Equal(RegexOptions.IgnoreCase, greeting.Options);
		Assert.Equal(90, greeting.Priority);

		DetectionSignature version = platform.Detection[1];
		Assert.Equal(DetectionSource.Command, version.Source);
		Assert.Equal("show version", version.Command);
		Assert.Equal(@"^FRRouting\s+\d", version.Pattern);
		Assert.Equal(RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline, version.Options);
		Assert.Equal(90, version.Priority);
		Assert.Equal(90, DetectionSignature.SPECIFIC_PRIORITY);
		Assert.Same(FrrPlatform.Fingerprints[0], greeting);
		Assert.Same(FrrPlatform.Fingerprints[1], version);
	}

	/// <summary>
	/// Verifies, for each text, whether the pattern of the greeting takes it: the sentence that <c>vtysh</c> prints at login, without regard to letter case and anywhere in the text; never a sentence that is cut, has another comma or another product, or a name with a blank inside.
	/// </summary>
	/// <param name="text">The login text.</param>
	/// <param name="isGreeting">Whether the fingerprint takes the text.</param>
	[Theory]
	[InlineData("Hello, this is FRRouting (version 10.7.1_git).", true)]
	[InlineData("hello, this is frrouting (version 10.7.1_git).", true)]
	[InlineData("HELLO, THIS IS FRROUTING", true)]
	[InlineData("\r\nHello, this is FRRouting (version 10.7.1_git).\r\nCopyright 1996-2005 Kunihiro Ishiguro, et al.\r\n", true)]
	[InlineData("% Can't open configuration file /etc/frr/vtysh.conf due to 'No such file or directory'.\r\nHello, this is FRRouting (version 10.7.1_git).", true)]
	[InlineData("Hello, this is FRRouting", true)]
	[InlineData("Hello this is FRRouting", false)]
	[InlineData("Hello, this is FRR", false)]
	[InlineData("Hello, this is FRRoutin", false)]
	[InlineData("Hello, this is  FRRouting", false)]
	[InlineData("Hello, this is Quagga (version 0.99.24).", false)]
	[InlineData("Hello, this is Zebra", false)]
	[InlineData("Welcome to the Nokia SR Linux CLI.", false)]
	[InlineData("", false)]
	public void Detection_PatternOfTheGreeting_TakesOnlyTheSentenceOfTheRoutingShell(string text, bool isGreeting)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		DetectionSignature greeting = FrrPlatform.Descriptor.Detection[0];

		// Act
		bool matched = Regex.IsMatch(text, greeting.Pattern, greeting.Options);

		// Assert
		Assert.Equal(isGreeting, matched);
	}

	/// <summary>
	/// Verifies, for each text, whether the pattern of the product line takes it: the product name at the start of a line followed by blanks and a digit, without regard to letter case, in a reply of one line or of several; never a blank or text before the name, a name that runs
	/// into the version, a version that does not begin with a digit, or another product. A line break between the name and the version counts as the gap, because the pattern uses a white-space class there (observed; whether that is intended is open, the Linux and the VyOS patterns allow blanks and tabs only).
	/// </summary>
	/// <param name="text">The reply to <c>show version</c>.</param>
	/// <param name="isProductLine">Whether the fingerprint takes the text.</param>
	[Theory]
	[InlineData("FRRouting 10.7.1_git (n1) on Linux(6.8.0-generic).", true)]
	[InlineData("frrouting 10.7.1", true)]
	[InlineData("FRROUTING 9", true)]
	[InlineData("FRRouting\t10.7.1", true)]
	[InlineData("FRRouting \t 10.7.1", true)]
	[InlineData("FRRouting\n10.7.1", true)]
	[InlineData("FRRouting\r\n10.7.1", true)]
	[InlineData("FRRouting 10.7.1_git (n1) on Linux(6.8.0-generic).\r\nCopyright 1996-2005 Kunihiro Ishiguro, et al.", true)]
	[InlineData("Last login: Mon Oct 26 09:12:44 2026\nFRRouting 10.7.1", true)]
	[InlineData("Last login: Mon Oct 26 09:12:44 2026\r\nFRRouting 10.7.1", true)]
	[InlineData(" FRRouting 10.7.1", false)]
	[InlineData("\tFRRouting 10.7.1", false)]
	[InlineData("x FRRouting 10.7.1", false)]
	[InlineData("Hello, this is FRRouting (version 10.7.1_git).", false)]
	[InlineData("The FRRouting 10.7.1", false)]
	[InlineData("FRRouting10.7.1", false)]
	[InlineData("FRRouting-10.7.1", false)]
	[InlineData("FRRouting x10.7.1", false)]
	[InlineData("FRRouting v10.7.1", false)]
	[InlineData("FRRouting (version 10.7.1)", false)]
	[InlineData("FRRouting", false)]
	[InlineData("FRRouting ", false)]
	[InlineData("Quagga 0.99.24", false)]
	[InlineData("Cisco IOS Software, Version 15.1", false)]
	[InlineData("", false)]
	public void Detection_PatternOfTheProductLine_TakesOnlyTheProductNameAtTheStartOfALine(string text, bool isProductLine)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		DetectionSignature version = FrrPlatform.Descriptor.Detection[1];

		// Act
		bool matched = Regex.IsMatch(text, version.Pattern, version.Options);

		// Assert
		Assert.Equal(isProductLine, matched);
	}

	/// <summary>
	/// Verifies the detection end to end, with the greeting of the login and with the commands alone: the registry of a host that added the driver reports FRR for the device at the accuracy of a fingerprint that only the platform prints, and the registry of a host that did not add
	/// it reports no such platform, because the detector reads the fingerprints from the descriptions of the registry only.
	/// </summary>
	/// <param name="withGreeting">Whether the device prints its banner and greeting at login.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Detect_AnFrrDevice_IsReportedOnlyByAHostThatAddedTheDriver(bool withGreeting)
	{
		// Arrange
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddFrrDriver());
		DeviceDriverRegistry without = RegistryOf(null);

		// Act
		DeviceTypeDetectionResult found = await DetectAsync(with, withGreeting, VERSION_REPLY);
		DeviceTypeDetectionResult missed = await DetectAsync(without, withGreeting, VERSION_REPLY);

		// Assert
		Assert.Equal("frr", found.BestMatch);
		Assert.Equal(90, found.BestAccuracy);
		Assert.Contains(found.Candidates, static candidate => candidate.DeviceType == "frr" && candidate.Accuracy == 90);
		Assert.NotEqual("frr", missed.BestMatch);
		Assert.DoesNotContain(missed.Candidates, static candidate => candidate.DeviceType == "frr");
	}

	/// <summary>
	/// Verifies that the greeting of the login alone is enough: a device that prints the greeting and rejects the <c>show version</c> command is reported as FRR at the accuracy of the specific fingerprints by a host that added the driver, and not by a host that did not.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task Detect_TheGreetingAlone_IsReportedAsFrrByAHostThatAddedTheDriverEvenWhenTheVersionCommandIsRejected()
	{
		// Arrange
		const string rejected = "% Unknown command: show version";
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddFrrDriver());
		DeviceDriverRegistry without = RegistryOf(null);

		// Act
		DeviceTypeDetectionResult found = await DetectAsync(with, true, rejected);
		DeviceTypeDetectionResult missed = await DetectAsync(without, true, rejected);

		// Assert
		Assert.Equal("frr", found.BestMatch);
		Assert.Equal(90, found.BestAccuracy);
		Assert.Contains(found.Candidates, static candidate => candidate.DeviceType == "frr" && candidate.Accuracy == 90);
		Assert.NotEqual("frr", missed.BestMatch);
		Assert.DoesNotContain(missed.Candidates, static candidate => candidate.DeviceType == "frr");
	}

	/// <summary>
	/// Verifies that a device that prints neither the greeting nor the product line is not reported as FRR by a host that added the driver: a banner that mentions the product only inside a sentence, and a version reply of another product, give no candidate, so the two
	/// fingerprints are exact and are not fooled by the echo of a command.
	/// </summary>
	/// <param name="banner">The text the device prints at login.</param>
	/// <param name="reply">The reply of the device to <c>show version</c>.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("Welcome to a router that runs something other than FRRouting.\r\n", "% Unknown command: show version")]
	[InlineData("\r\n", "Quagga 0.99.24 (n1) on Linux.")]
	[InlineData("\r\n", "  FRRouting 10.7.1_git")]
	[InlineData("\r\n", "% Unknown command: show version")]
	public async Task Detect_ADeviceThatIsNotFrr_IsNotReportedAsFrrEvenWhenTheDriverIsAdded(string banner, string reply)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(banner);
		ArgumentNullException.ThrowIfNull(reply);
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddFrrDriver());

		// Act
		DeviceTypeDetectionResult result = await DetectAsync(registry, banner, reply);

		// Assert
		Assert.NotEqual("frr", result.BestMatch);
		Assert.DoesNotContain(result.Candidates, static candidate => candidate.DeviceType == "frr");
	}

	/// <summary>
	/// Verifies the priority against the other platforms that keep their fingerprints and run a routing stack (the VyOS driver is added to the registry here): a VyOS shell is reported as VyOS alone, because the reply to <c>show version</c> of VyOS holds no FRR product line, and an FRR router is reported as FRR alone, so
	/// neither fingerprint reports the other platform next to it.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task Detect_AVyosShellAndAnFrrShell_AreEachReportedAsTheirOwnPlatformOnly()
	{
		// Arrange
		const string VYOS_VERSION = "Version:          VyOS 1.4.0\nRelease train:    sagitta";
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddFrrDriver().AddVyosDriver());

		// Act
		DeviceTypeDetectionResult vyos = await DetectAsync(registry, string.Empty, VYOS_VERSION);
		DeviceTypeDetectionResult frr = await DetectAsync(registry, "Hello, this is FRRouting (version 10.7.1_git).\r\n", VERSION_REPLY);

		// Assert
		Assert.Equal(["vyos:90"], vyos.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}"));
		Assert.Equal("vyos", vyos.BestMatch);
		Assert.Equal(["frr:90"], frr.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}"));
		Assert.Equal("frr", frr.BestMatch);
	}
}
