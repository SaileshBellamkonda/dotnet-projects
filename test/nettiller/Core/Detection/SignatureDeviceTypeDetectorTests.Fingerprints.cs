// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Detection;

/// <content>
/// The fingerprints of the vendor platforms: for each platform, the replies to its command that identify it and the replies that look similar but do not, the effect of letter case, the rules
/// that decide which replies are scored, when the run stops, and in which order the commands are probed.
/// </content>
/// <remarks>
/// Each row is a reply to one command and the candidates the detector reports for it, written as <c>platform=accuracy</c> separated by semicolons (an empty text means no candidate). The commands
/// the reply does not answer are answered with an empty output.
/// </remarks>
public sealed partial class SignatureDeviceTypeDetectorTests
{
	private const string JUNOS = "juniper_junos=90";

	private const string ROUTEROS = "mikrotik_routeros=90";

	private static readonly string[] _commandsOfTheOtherPlatforms = ["show version", "display version", "get system status", "show system info", "uname -a"];

	/// <summary>Gets every command a device is probed with: the commands of the other platforms and the probe of MikroTik RouterOS, which is the command of its signature.</summary>
	private static string[] AllCommands => [.. _commandsOfTheOtherPlatforms, RouterOsProbe().Command];

	#region Fingerprints

	/// <summary>
	/// Verifies the fingerprints of Junos: each alternative alone identifies it, in any place of the reply except that the <c>Junos:</c> line must start the line, and look-alikes (a leading
	/// blank, text before it, a package line without the word of the software, the Evolved name) identify nothing.
	/// </summary>
	/// <param name="reply">The reply to <c>show version</c>.</param>
	/// <param name="expected">The candidates.</param>
	[Theory]
	[MemberData(nameof(JunosReplies))]
	public async Task Detect_WithAReplyToShowVersion_ReportsJunosOnlyForItsFingerprints(string reply, string expected)
	{
		// Act
		DeviceTypeDetectionResult result = await DetectReplyAsync("show version", reply);

		// Assert
		Assert.Equal(Candidates(expected), result.Candidates);
	}

	/// <summary>
	/// Verifies the fingerprints of FortiOS: the product name of the firewall or of the operating system identifies it, and the names of other Fortinet products, FortiWiFi included, do not.
	/// </summary>
	/// <param name="reply">The reply to <c>get system status</c>.</param>
	/// <param name="expected">The candidates.</param>
	[Theory]
	[MemberData(nameof(FortinetReplies))]
	public async Task Detect_WithAReplyToGetSystemStatus_ReportsFortinetOnlyForItsFingerprints(string reply, string expected)
	{
		// Act
		DeviceTypeDetectionResult result = await DetectReplyAsync("get system status", reply);

		// Assert
		Assert.Equal(Candidates(expected), result.Candidates);
	}

	/// <summary>
	/// Verifies the fingerprints of NX-OS: the operating system name in full, or the short name as a word of its own, identifies it; the short name inside a longer word does not.
	/// </summary>
	/// <param name="reply">The reply to <c>show version</c>.</param>
	/// <param name="expected">The candidates.</param>
	[Theory]
	[MemberData(nameof(NxosReplies))]
	public async Task Detect_WithAReplyToShowVersion_ReportsNxosOnlyForItsFingerprints(string reply, string expected)
	{
		// Act
		DeviceTypeDetectionResult result = await DetectReplyAsync("show version", reply);

		// Assert
		Assert.Equal(Candidates(expected), result.Candidates);
	}

	/// <summary>
	/// Verifies the fingerprints of EOS: the vendor name and the name of the virtual switch, each as a word of its own, identify it; the container image, longer words and the headings of the version
	/// block alone do not.
	/// </summary>
	/// <param name="reply">The reply to <c>show version</c>.</param>
	/// <param name="expected">The candidates.</param>
	[Theory]
	[MemberData(nameof(AristaReplies))]
	public async Task Detect_WithAReplyToShowVersion_ReportsEosOnlyForItsFingerprints(string reply, string expected)
	{
		// Act
		DeviceTypeDetectionResult result = await DetectReplyAsync("show version", reply);

		// Assert
		Assert.Equal(Candidates(expected), result.Candidates);
	}

	/// <summary>
	/// Verifies the fingerprints of the ASA: the long product name, or the short one as a word of its own, identifies it; the virtual form, the name without the vendor and other products do not.
	/// </summary>
	/// <param name="reply">The reply to <c>show version</c>.</param>
	/// <param name="expected">The candidates.</param>
	[Theory]
	[MemberData(nameof(AsaReplies))]
	public async Task Detect_WithAReplyToShowVersion_ReportsAsaOnlyForItsFingerprints(string reply, string expected)
	{
		// Act
		DeviceTypeDetectionResult result = await DetectReplyAsync("show version", reply);

		// Assert
		Assert.Equal(Candidates(expected), result.Candidates);
	}

	/// <summary>
	/// Verifies the fingerprints of IOS and IOS XR: each banner of IOS alone identifies it, the IOS XR banner identifies only IOS XR, and a reply with both banners is a tie. The spellings that
	/// differ in a character do not identify either.
	/// </summary>
	/// <param name="reply">The reply to <c>show version</c>.</param>
	/// <param name="expected">The candidates.</param>
	[Theory]
	[MemberData(nameof(CiscoReplies))]
	public async Task Detect_WithAReplyToShowVersion_ReportsIosAndIosXrOnlyForTheirFingerprints(string reply, string expected)
	{
		// Act
		DeviceTypeDetectionResult result = await DetectReplyAsync("show version", reply);

		// Assert
		Assert.Equal(Candidates(expected), result.Candidates);
		Assert.Equal(string.Equals(expected, "cisco_ios=90;cisco_xr=90", StringComparison.Ordinal), result.IsTie);
	}

	/// <summary>
	/// Verifies the fingerprints of Huawei VRP and VRPv8: the software banner identifies VRP with the accuracy of a platform whose banner many families share, a version that starts with the digit
	/// 8 and no other digit identifies VRPv8 as well and ranks it first, and every other version, spacing or wording identifies VRP only or nothing.
	/// </summary>
	/// <param name="reply">The reply to <c>display version</c>.</param>
	/// <param name="expected">The candidates.</param>
	[Theory]
	[MemberData(nameof(HuaweiReplies))]
	public async Task Detect_WithAReplyToDisplayVersion_ReportsVrpAndVrpv8OnlyForTheirFingerprints(string reply, string expected)
	{
		// Act
		DeviceTypeDetectionResult result = await DetectReplyAsync("display version", reply);

		// Assert
		Assert.Equal(Candidates(expected), result.Candidates);
	}

	/// <summary>
	/// Verifies the fingerprint of Linux: a line that starts with the kernel name, a host name and a release that starts with a digit identifies it, with the accuracy of a platform that many
	/// network systems share; other kernels, a missing release, a leading blank and text before the kernel name do not.
	/// </summary>
	/// <param name="reply">The reply to <c>uname -a</c>.</param>
	/// <param name="expected">The candidates.</param>
	[Theory]
	[MemberData(nameof(LinuxReplies))]
	public async Task Detect_WithAReplyToUname_ReportsLinuxOnlyForItsFingerprint(string reply, string expected)
	{
		// Act
		DeviceTypeDetectionResult result = await DetectReplyAsync("uname -a", reply);

		// Assert
		Assert.Equal(Candidates(expected), result.Candidates);
	}

	/// <summary>
	/// Verifies the fingerprint of PAN-OS: the model row with a platform name that starts with <c>PA</c> after at least one blank or tab identifies it, Panorama included; a row without the blank,
	/// another model family and the other rows of the information do not.
	/// </summary>
	/// <param name="reply">The reply to <c>show system info</c>.</param>
	/// <param name="expected">The candidates.</param>
	[Theory]
	[MemberData(nameof(PanosReplies))]
	public async Task Detect_WithAReplyToShowSystemInfo_ReportsPanosOnlyForItsFingerprint(string reply, string expected)
	{
		// Act
		DeviceTypeDetectionResult result = await DetectReplyAsync("show system info", reply);

		// Assert
		Assert.Equal(Candidates(expected), result.Candidates);
	}

	/// <summary>
	/// Verifies the fingerprint of RouterOS 7: the listing of <c>/system resource print</c> with a version of the 7 series and the product line identifies it, and a Linux kernel line or the version line alone do not.
	/// A platform that is not registered fails every row, the rows that expect no candidate included.
	/// </summary>
	/// <param name="reply">The reply to the probe.</param>
	/// <param name="expected">The candidates.</param>
	[Theory]
	[MemberData(nameof(RouterOsReplies))]
	public async Task Detect_WithAReplyToTheResourcePrint_ReportsRouterOsOnlyForItsFingerprint(string reply, string expected)
	{
		// Arrange
		DetectionSignature probe = RouterOsProbe();

		// Act
		DeviceTypeDetectionResult result = await DetectReplyAsync(probe.Command, reply);

		// Assert
		Assert.Equal(Candidates(expected), result.Candidates);
	}

	/// <summary>
	/// Verifies that a RouterOS device and a Linux host are told apart: the probe of RouterOS is sent and recognizes the router, and the Linux host is reported as Linux and never as RouterOS.
	/// </summary>
	[Fact]
	public async Task Detect_ARouterOsDeviceAndALinuxHost_AreToldApart()
	{
		// Arrange
		DetectionSignature probe = RouterOsProbe();

		// Act
		(DeviceTypeDetectionResult router, ScriptedDeviceTransport routerTransport) = await DetectAsync(DetectionDevices.MikroTik, withBanner: false);
		(DeviceTypeDetectionResult host, _) = await DetectAsync(DetectionDevices.Linux, withBanner: false);

		// Assert
		Assert.Equal("mikrotik_routeros", router.BestMatch);
		Assert.Equal(90, router.BestAccuracy);
		Assert.Contains(probe.Command + "\n", Sent(routerTransport));
		Assert.Equal("linux", host.BestMatch);
		Assert.DoesNotContain(host.Candidates, static candidate => candidate.DeviceType == "mikrotik_routeros");
	}

	/// <summary>
	/// Verifies that a host that added the default drivers and then removed them never has a RouterOS router reported: the registry of the same host held the platform before the removal, the signature goes with the driver, so the probe of RouterOS is not sent, and no candidate and no best match is the platform.
	/// </summary>
	[Fact]
	public async Task Detect_ARouterOsDeviceOnAHostThatRemovedTheMikroTikDriver_NeverReportsTheRemovedType()
	{
		// Arrange
		string probe = RouterOsProbe().Command;
		DeviceDriverRegistry with = TestRegistries.Build(static _ => { });
		DeviceDriverRegistry without = TestRegistries.Build(static drivers => drivers.RemoveDefaultDrivers());

		// Act
		(DeviceTypeDetectionResult result, ScriptedDeviceTransport transport) = await DetectAsync(DetectionDevices.MikroTik.Attach(_time, withBanner: false), registry: without);

		// Assert
		Assert.True(with.TryGetPlatform("mikrotik_routeros", out _), "The registry held no platform for mikrotik_routeros before the removal, so the removal proves nothing.");
		Assert.False(without.TryGetPlatform("mikrotik_routeros", out _));
		Assert.NotEqual("mikrotik_routeros", result.BestMatch);
		Assert.DoesNotContain(result.Candidates, static candidate => candidate.DeviceType == "mikrotik_routeros");
		Assert.DoesNotContain(probe + "\n", Sent(transport));
	}

	/// <summary>Finds the signature that probes MikroTik RouterOS with a command.</summary>
	/// <returns>The signature.</returns>
	private static DetectionSignature RouterOsProbe()
	{
		Assert.True(AllDrivers.Registry.TryGetPlatform("mikrotik_routeros", out PlatformDescriptor? platform), "The driver registry holds no platform for mikrotik_routeros.");
		DetectionSignature[] commands = [.. platform.Detection.Where(static signature => signature.Source == DetectionSource.Command)];
		Assert.NotEmpty(commands);
		Assert.Single(commands.Select(static signature => signature.Command).Distinct(StringComparer.Ordinal));
		return commands[0];
	}

	#endregion

	#region Early stop and the order of the commands

	/// <summary>
	/// Verifies that detection stops after the first command when a platform reaches the early-stop accuracy of 90.
	/// </summary>
	[Fact]
	public async Task Detect_WhenAPlatformReachesTheEarlyStopAccuracy_SendsOnlyTheFirstCommand()
	{
		// Arrange
		DetectionDevice device = DetectionDevices.Of("cisco_ios");

		// Act
		(DeviceTypeDetectionResult result, ScriptedDeviceTransport transport) = await DetectAsync(device, withBanner: false);

		// Assert
		Assert.Equal("cisco_ios", result.BestMatch);
		Assert.Equal(["show version\n"], Sent(transport));
	}

	/// <summary>
	/// Verifies that a platform whose accuracy is 75 needs every probe with the default early-stop accuracy, and that the shell command is the last one.
	/// </summary>
	[Fact]
	public async Task Detect_ForALinuxHost_ProbesEveryCommandBeforeItReports()
	{
		// Arrange
		DetectionDevice device = DetectionDevices.Linux;

		// Act
		(DeviceTypeDetectionResult result, ScriptedDeviceTransport transport) = await DetectAsync(device, withBanner: false);

		// Assert
		List<string> sent = Sent(transport);
		Assert.Equal([new DeviceTypeMatch("linux", 75)], result.Candidates);
		Assert.Equal(AllCommands.Order(StringComparer.Ordinal), sent.Select(static line => line.TrimEnd('\n')).Order(StringComparer.Ordinal));
		Assert.Equal("uname -a\n", sent[^1]);
	}

	/// <summary>
	/// Verifies that lowering the early-stop accuracy to 75 lets a platform of that accuracy end the run after its own command.
	/// </summary>
	[Fact]
	public async Task Detect_WithTheEarlyStopLoweredTo75_StopsAtTheHuaweiCommand()
	{
		// Arrange
		DetectionDevice device = DetectionDevices.Of("huawei");

		// Act
		(DeviceTypeDetectionResult result, ScriptedDeviceTransport transport) = await DetectAsync(device, withBanner: false, options: new DeviceTypeDetectionOptions { EarlyStopAccuracy = 75 });

		// Assert
		Assert.Equal("huawei", result.BestMatch);
		Assert.Equal("display version\n", Sent(transport)[^1]);
		Assert.DoesNotContain("uname -a\n", Sent(transport));
	}

	/// <summary>
	/// Verifies the order of the commands when nothing matches: every distinct command once, <c>show version</c> first and the others by the highest priority of their signatures and then by their text, so the shell command of the shared fingerprint is last.
	/// </summary>
	[Fact]
	public async Task Detect_WhenNothingMatches_ProbesShowVersionThenByPriorityThenText()
	{
		// Arrange
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time, "\r\nhost# ").Emit("host# ");
		transport.Responder = static write => [new ScriptChunk(write.TrimEnd('\r', '\n') + "\r\nhost# ")];

		// Act
		(DeviceTypeDetectionResult result, _) = await DetectAsync(transport);

		// Assert
		List<string> sent = Sent(transport);
		Assert.Empty(result.Candidates);
		Assert.Equal(
			["show version", "/system resource print without-paging", "display version", "get system status", "show system info", "uname -a"],
			sent.Select(static line => line.TrimEnd('\n')));
	}

	/// <summary>
	/// Verifies that a hint of a platform with setup steps writes those steps first, and probes a command of that platform before any other.
	/// </summary>
	/// <param name="platform">The hinted platform.</param>
	/// <param name="command">The signature command of the platform.</param>
	[Theory]
	[InlineData("juniper_junos", "show version")]
	[InlineData("paloalto_panos", "show system info")]
	[InlineData("huawei", "display version")]
	public async Task Detect_WithAHintOfAPlatformWithSetup_WritesTheSetupThenProbesItsOwnCommand(string platform, string command)
	{
		// Arrange
		string[] setup = [.. AllDrivers.Registry.Resolve(platform).Platform.Setup.Select(static step => step.Command)];
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time, "\r\nhost# ").Emit("host# ");
		transport.Responder = static write => [new ScriptChunk(write.TrimEnd('\r', '\n') + "\r\nhost# ")];

		// Act
		(_, _) = await DetectAsync(transport, hint: platform);

		// Assert
		List<string> sent = Sent(transport);
		Assert.NotEmpty(setup);
		Assert.Equal(setup.Order(StringComparer.Ordinal), sent.Take(setup.Length).Select(static line => line.TrimEnd('\n')).Order(StringComparer.Ordinal));
		Assert.Equal(command + "\n", sent[setup.Length]);
	}

	/// <summary>
	/// Verifies that a device that never answers is probed once per command, yields no candidate, and the run ends within the total time of the options.
	/// </summary>
	[Fact]
	public async Task Detect_WhenTheDeviceIsSilentWithTheDefaultOptions_ProbesEachCommandOnceAndReportsNothing()
	{
		// Arrange
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time);
		transport.Responder = static _ => [];
		TimeSpan before = _time.Elapsed;

		// Act
		(DeviceTypeDetectionResult result, _) = await DetectAsync(transport);

		// Assert
		List<string> sent = Sent(transport);
		Assert.Empty(result.Candidates);
		Assert.Equal(AllCommands.Order(StringComparer.Ordinal), sent.Select(static line => line.TrimEnd('\n')).Order(StringComparer.Ordinal));
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromSeconds(45), TimeSpan.FromSeconds(60));
	}

	#endregion

	#region Helpers

	private static DeviceTypeMatch[] Candidates(string? expected) =>
		string.IsNullOrEmpty(expected)
			? []
			: [.. expected.Split(';').Select(static item => item.Split('=')).Select(static parts => new DeviceTypeMatch(parts[0], int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture)))];

	private async Task<DeviceTypeDetectionResult> DetectReplyAsync(string command, string reply)
	{
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time, "\r\nhost# ").Emit("host# ");
		transport.Responder = write =>
		{
			string line = write.TrimEnd('\r', '\n');
			string output = line == command ? reply : string.Empty;
			return [new ScriptChunk(line + "\r\n" + (output.Length == 0 ? string.Empty : output + "\r\n") + "host# ")];
		};
		(DeviceTypeDetectionResult result, _) = await DetectAsync(transport);
		return result;
	}

	[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "The test changes the case of a device reply on purpose to prove that matching does not depend on it.")]
	private static Dictionary<string, string> ChangeCase(IReadOnlyDictionary<string, string> replies, bool upper) =>
		replies.ToDictionary(static pair => pair.Key, pair => upper ? pair.Value.ToUpperInvariant() : pair.Value.ToLowerInvariant(), StringComparer.Ordinal);

	#endregion
}
