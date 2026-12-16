// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Vyos;

public sealed partial class VyosDataTests
{
	/// <summary>
	/// Verifies the fingerprints of the platform with fixed literals: the greeting that the login shell prints, read from the login text with the default options, and the product line of <c>show version</c>, read line by line without regard to letter case, both at the priority
	/// of a fingerprint that only the platform prints.
	/// </summary>
	[Fact]
	public void Detection_OfThePlatform_HoldsTheGreetingAndTheProductLineAtTheSpecificPriority()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddVyosDriver());

		// Act
		bool described = registry.TryGetPlatform(KEY, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		Assert.Equal(2, platform!.Detection.Count);

		DetectionSignature greeting = platform.Detection[0];
		Assert.Equal(DetectionSource.LoginText, greeting.Source);
		Assert.Equal(string.Empty, greeting.Command);
		Assert.Equal("Welcome to VyOS!", greeting.Pattern);
		Assert.Equal(RegexOptions.IgnoreCase, greeting.Options);
		Assert.Equal(90, greeting.Priority);

		DetectionSignature version = platform.Detection[1];
		Assert.Equal(DetectionSource.Command, version.Source);
		Assert.Equal("show version", version.Command);
		Assert.Equal(@"^Version:[ \t]+VyOS\b", version.Pattern);
		Assert.Equal(RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline, version.Options);
		Assert.Equal(90, version.Priority);
		Assert.Equal(90, DetectionSignature.SPECIFIC_PRIORITY);
		Assert.Same(VyosPlatform.Fingerprints[0], greeting);
		Assert.Same(VyosPlatform.Fingerprints[1], version);
	}

	/// <summary>
	/// Verifies, for each text, whether the pattern of the greeting takes it: the sentence that VyOS prints at login, without regard to letter case and anywhere in the text; never a sentence that is cut, has no exclamation mark, has another gap or another product.
	/// </summary>
	/// <param name="text">The login text.</param>
	/// <param name="isGreeting">Whether the fingerprint takes the text.</param>
	[Theory]
	[InlineData("Welcome to VyOS!", true)]
	[InlineData("welcome to vyos!", true)]
	[InlineData("WELCOME TO VYOS!", true)]
	[InlineData("Welcome to VyOS!\r\n\r\n   ┌── ┐\r\n   . VyOS 2026.03\r\n", true)]
	[InlineData("\r\nWelcome to VyOS!\r\n", true)]
	[InlineData("Last login: Fri Oct  9 12:51:13 2026 from 192.168.127.1\r\r\nWelcome to VyOS!", true)]
	[InlineData("Welcome to VyOS", false)]
	[InlineData("Welcome to VyOS.", false)]
	[InlineData("Welcome to  VyOS!", false)]
	[InlineData("Welcome  to VyOS!", false)]
	[InlineData("Welcome to Vyatta!", false)]
	[InlineData("Welcome to the Nokia SR Linux CLI.", false)]
	[InlineData("Hello, this is FRRouting (version 10.7.1_git).", false)]
	[InlineData("", false)]
	public void Detection_PatternOfTheGreeting_TakesOnlyTheSentenceOfTheLoginShell(string text, bool isGreeting)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		DetectionSignature greeting = VyosPlatform.Descriptor.Detection[0];

		// Act
		bool matched = Regex.IsMatch(text, greeting.Pattern, greeting.Options);

		// Assert
		Assert.Equal(isGreeting, matched);
	}

	/// <summary>
	/// Verifies, for each text, whether the pattern of the product line takes it: the word <c>Version</c> and a colon at the start of a line, blanks, and the product name as a whole word, without regard to letter case, in a reply of one line or of several; never a blank or text
	/// before the word, no blank after the colon, a name that runs into more letters or digits, or another product.
	/// </summary>
	/// <param name="text">The reply to <c>show version</c>.</param>
	/// <param name="isProductLine">Whether the fingerprint takes the text.</param>
	[Theory]
	[InlineData("Version:          VyOS 1.3.3", true)]
	[InlineData("version: vyos 1.4", true)]
	[InlineData("VERSION: VYOS", true)]
	[InlineData("Version:\tVyOS 2026.03", true)]
	[InlineData("Version: \t VyOS 2026.03", true)]
	[InlineData("Version:          VyOS 1.3.3\nRelease train:    equuleus", true)]
	[InlineData("Version:          VyOS 2026.03\r\nRelease train:    circinus\r\n", true)]
	[InlineData("show version\r\nVersion:          VyOS 2026.03\r\nRelease train:    circinus", true)]
	[InlineData("Version: VyOS-1.3", true)]
	[InlineData("Version: VyOS", true)]
	[InlineData(" Version: VyOS 1.3.3", false)]
	[InlineData("\tVersion: VyOS 1.3.3", false)]
	[InlineData("x Version: VyOS 1.3.3", false)]
	[InlineData("Version:VyOS 1.3.3", false)]
	[InlineData("Version: VyOSx", false)]
	[InlineData("Version: VyOS1", false)]
	[InlineData("Version: VyOS_2", false)]
	[InlineData("Version: Vyatta 6.6", false)]
	[InlineData("Release train: VyOS", false)]
	[InlineData("Version: Cisco IOS Software", false)]
	[InlineData("FRRouting 10.7.1_git (n1) on Linux(6.8.0-generic).", false)]
	[InlineData("", false)]
	public void Detection_PatternOfTheProductLine_TakesOnlyTheVersionLineThatNamesTheProduct(string text, bool isProductLine)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		DetectionSignature version = VyosPlatform.Descriptor.Detection[1];

		// Act
		bool matched = Regex.IsMatch(text, version.Pattern, version.Options);

		// Assert
		Assert.Equal(isProductLine, matched);
	}

	/// <summary>
	/// Verifies the detection end to end, with the greeting of the login and with the reply to <c>show version</c> alone: the registry of a host that added the driver reports VyOS for the device at the accuracy of a fingerprint that only the platform prints, and the registry of a host
	/// that did not add it reports no such platform, because the detector reads the fingerprints from the descriptions of the registry only.
	/// </summary>
	/// <param name="banner">The text the device prints at login.</param>
	/// <param name="versionReply">The reply of the device to <c>show version</c>.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("Welcome to VyOS!\r\n", "% Unknown command")]
	[InlineData("", VYOS_VERSION)]
	[InlineData("Welcome to VyOS!\r\n", VYOS_VERSION)]
	public async Task Detect_AVyosDevice_IsReportedOnlyByAHostThatAddedTheDriver(string banner, string versionReply)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(banner);
		ArgumentNullException.ThrowIfNull(versionReply);
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddVyosDriver());
		DeviceDriverRegistry without = RegistryOf(null);

		// Act
		DeviceTypeDetectionResult found = await DetectAsync(with, banner, string.Empty, versionReply);
		DeviceTypeDetectionResult missed = await DetectAsync(without, banner, string.Empty, versionReply);

		// Assert
		Assert.Equal("vyos", found.BestMatch);
		Assert.Equal(90, found.BestAccuracy);
		Assert.Equal(["vyos:90"], found.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}"));
		Assert.NotEqual("vyos", missed.BestMatch);
		Assert.DoesNotContain(missed.Candidates, static candidate => candidate.DeviceType == "vyos");
	}

	/// <summary>
	/// Verifies that a device that prints neither the greeting nor the product line is not reported as VyOS by a host that added the driver: a banner that mentions the product only inside a sentence, and a version reply of another product or with a blank before the word, give no
	/// candidate, so the two fingerprints are exact and are not fooled by the echo of a command.
	/// </summary>
	/// <param name="banner">The text the device prints at login.</param>
	/// <param name="reply">The reply of the device to <c>show version</c>.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("Welcome to a router that runs something other than VyOS.\r\n", "% Unknown command: show version")]
	[InlineData("\r\n", "Version: Cisco IOS Software, Version 15.1")]
	[InlineData("\r\n", "  Version:          VyOS 1.4.0")]
	[InlineData("\r\n", "% Unknown command: show version")]
	public async Task Detect_ADeviceThatIsNotVyos_IsNotReportedAsVyosEvenWhenTheDriverIsAdded(string banner, string reply)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(banner);
		ArgumentNullException.ThrowIfNull(reply);
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddVyosDriver());

		// Act
		DeviceTypeDetectionResult result = await DetectAsync(registry, banner, string.Empty, reply);

		// Assert
		Assert.NotEqual("vyos", result.BestMatch);
		Assert.DoesNotContain(result.Candidates, static candidate => candidate.DeviceType == "vyos");
	}

	/// <summary>
	/// Verifies the priority against the Linux shell that VyOS also is: a VyOS login shell answers <c>uname -a</c> with a Linux kernel line as well, but the router platform is reported at the specific accuracy and the Linux platform, whose accuracy is the shared one, is not
	/// reported next to it; a plain Linux host that does not know the VyOS command is reported as Linux alone; and a host that did not add the VyOS driver reports the same VyOS shell as Linux. The registry holds the default drivers, so the Linux driver is registered in all three.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task Detect_AVyosShellThatAnswersUnameA_IsReportedAsVyosAndNotAsLinux()
	{
		// Arrange
		DeviceDriverRegistry withVyos = TestRegistries.Build(static drivers => drivers.AddVyosDriver());
		DeviceDriverRegistry withoutVyos = TestRegistries.Build(static drivers => drivers.RemoveVyosDriver());

		// Act
		DeviceTypeDetectionResult vyos = await DetectAsync(withVyos, "Welcome to VyOS!\r\n", KERNEL_LINE, VYOS_VERSION);
		DeviceTypeDetectionResult vyosByCommands = await DetectAsync(withVyos, string.Empty, KERNEL_LINE, VYOS_VERSION);
		DeviceTypeDetectionResult plain = await DetectAsync(withVyos, string.Empty, "Linux host 6.8.0-generic #1 SMP x86_64 GNU/Linux", "bash: show: command not found");
		DeviceTypeDetectionResult vyosWithoutTheDriver = await DetectAsync(withoutVyos, "Welcome to VyOS!\r\n", KERNEL_LINE, VYOS_VERSION);

		// Assert
		Assert.Equal(["vyos:90"], vyos.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}"));
		Assert.Equal("vyos", vyos.BestMatch);
		Assert.Equal(["vyos:90"], vyosByCommands.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}"));
		Assert.Equal(["linux:75"], plain.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}"));
		Assert.Equal("linux", plain.BestMatch);
		Assert.Equal(["linux:75"], vyosWithoutTheDriver.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}"));
		Assert.Equal("linux", vyosWithoutTheDriver.BestMatch);
	}
}
