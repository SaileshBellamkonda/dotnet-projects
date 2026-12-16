// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Detection;

/// <summary>
/// Tests of the detection of a device type from the signatures of the platforms: the banner, the commands, the ranking and the ties, the session setup of a hinted platform, and the limits.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class SignatureDeviceTypeDetectorTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Gets the position and the platform of every device of the detection tests, for theory data.</summary>
	public static TheoryData<int, string> DeviceIndexes
	{
		get
		{
			TheoryData<int, string> data = [];
			for (int index = 0; index < DetectionDevices.All.Count; index++)
			{
				data.Add(index, DetectionDevices.All[index].Platform);
			}

			return data;
		}
	}

	private async Task<(DeviceTypeDetectionResult Result, ScriptedDeviceTransport Transport)> DetectAsync(
		ScriptedDeviceTransport transport,
		string? hint = null,
		DeviceTypeDetectionOptions? options = null,
		DeviceDriverRegistry? registry = null)
	{
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		SignatureDeviceTypeDetector detector = new(registry ?? AllDrivers.Registry, _time);
		DeviceTypeDetectionResult result = await detector.DetectAsync(session, hint, options ?? new DeviceTypeDetectionOptions(), Ct);
		return (result, transport);
	}

	private Task<(DeviceTypeDetectionResult Result, ScriptedDeviceTransport Transport)> DetectAsync(DetectionDevice device, bool withBanner = true, string? hint = null, DeviceTypeDetectionOptions? options = null) =>
		DetectAsync(device.Attach(_time, withBanner), hint, options);

	#region the three lab platforms

	/// <summary>
	/// Verifies, for SR Linux: its banner, which arrives after a pause (the CLI starts after the line of the last login), names it, and nothing is sent. Fails when the login read stops at the first pause.
	/// </summary>
	[Fact]
	public async Task DetectSrl_ByItsBanner_SendsNothing()
	{
		// Arrange
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time, DetectionDevices.Srl.Prompt).Emit("Last login: Sun Oct 25 04:43:32 2026 from 192.0.2.1\r\n\r\n");
		_ = transport.EmitAfter(TimeSpan.FromSeconds(1.5), "Loading environment configuration file(s): ['/etc/opt/srlinux/srlinux.rc']\r\nWelcome to the Nokia SR Linux CLI.\r\n\r\n" + DetectionDevices.Srl.Prompt);

		// The CLI is not running yet, so the Enter the session presses when it opens is not answered.
		transport.Responder = static write => write == "\n" ? [] : null;

		// Act
		(DeviceTypeDetectionResult result, _) = await DetectAsync(transport);

		// Assert
		Assert.Equal("nokia_srl", result.BestMatch);
		Assert.Equal(90, result.BestAccuracy);
		Assert.Empty(Sent(transport));
	}

	/// <summary>
	/// Verifies, for FRR: its banner names it and nothing is sent.
	/// </summary>
	[Fact]
	public async Task DetectFrr_ByItsBanner_SendsNothing()
	{
		// Arrange
		ScriptedDeviceTransport transport = DetectionDevices.Frr.Attach(_time);

		// Act
		(DeviceTypeDetectionResult result, _) = await DetectAsync(transport);

		// Assert
		Assert.Equal("frr", result.BestMatch);
		Assert.Empty(Sent(transport));
	}

	/// <summary>
	/// Verifies, for VyOS: its banner names it and nothing is sent, so the Linux line its login shell would print is never asked for.
	/// </summary>
	[Fact]
	public async Task DetectVyos_ByItsBanner_SendsNothing()
	{
		// Arrange
		ScriptedDeviceTransport transport = DetectionDevices.Vyos.Attach(_time);

		// Act
		(DeviceTypeDetectionResult result, _) = await DetectAsync(transport);

		// Assert
		Assert.Equal("vyos", result.BestMatch);
		Assert.Empty(Sent(transport));
	}

	/// <summary>
	/// Verifies, for the three lab platforms without a banner: the first command recognizes each, the run stops there, and VyOS, whose shell answers <c>uname -a</c> with a Linux line, is not reported as Linux.
	/// </summary>
	/// <param name="platform">The platform.</param>
	[Theory]
	[InlineData("nokia_srl")]
	[InlineData("frr")]
	[InlineData("vyos")]
	public async Task DetectLabPlatforms_ByCommandsAlone_StopsAtTheFirstCommand(string platform)
	{
		// Arrange
		DetectionDevice device = DetectionDevices.Of(platform);

		// Act
		(DeviceTypeDetectionResult result, ScriptedDeviceTransport transport) = await DetectAsync(device, withBanner: false);

		// Assert
		Assert.Equal(platform, result.BestMatch);
		Assert.Equal([new DeviceTypeMatch(platform, 90)], result.Candidates);
		Assert.Equal(["show version\n"], Sent(transport));
	}

	/// <summary>
	/// Verifies, for SR Linux whose CLI answers late: the output of a command arrives after its echo and a repaint of the prompt, so the reply is read on until it ends like a prompt and the table of
	/// <c>show version</c> is not taken for the reply of the next command.
	/// </summary>
	[Fact]
	public async Task DetectSrl_WhenTheOutputFollowsTheEchoAfterAPause_ReadsTheWholeReply()
	{
		// Arrange
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time, DetectionDevices.Srl.Prompt);
		_ = transport.Emit(DetectionDevices.Srl.Banner.Replace("Welcome to the Nokia SR Linux CLI.", "Welcome.", StringComparison.Ordinal) + DetectionDevices.Srl.Prompt);
		transport.Responder = write => write.TrimEnd() == "show version"
			?
			[
				new ScriptChunk("show version\r\n" + DetectionDevices.Srl.Prompt + "show version\r\n"),
				new ScriptChunk(DetectionDevices.Srl.Replies["show version"] + "\r\n" + DetectionDevices.Srl.Prompt, TimeSpan.FromSeconds(1.2)),
			]
			: null;

		// Act
		(DeviceTypeDetectionResult result, _) = await DetectAsync(transport);

		// Assert
		Assert.Equal("nokia_srl", result.BestMatch);
	}

	/// <summary>
	/// Verifies, for SR Linux whose replies lag by one command, as a generic session saw it before the CLI was ready: the output of every command arrives with the reply of the next one. The table of
	/// <c>show version</c> is then in the reply to <c>display version</c>, and the Linux line of the table (<c>OS : SR Linux</c>) must not be taken for the reply of <c>uname -a</c>. Nothing is reported, and in particular not Linux.
	/// </summary>
	[Fact]
	public async Task DetectSrl_WhenEveryReplyArrivesWithTheNextCommand_ReportsNothingAndNotLinux()
	{
		// Arrange
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time, DetectionDevices.Srl.Prompt);
		_ = transport.Emit(DetectionDevices.Srl.Prompt);
		string carried = string.Empty;
		transport.Responder = write =>
		{
			string command = write.TrimEnd();
			string output = DetectionDevices.Srl.Replies.TryGetValue(command, out string? reply) ? reply : DetectionDevices.Srl.Unknown;
			string delivered = carried + command + "\r\n" + DetectionDevices.Srl.Prompt;
			carried = output + "\r\n";
			return [new ScriptChunk(delivered)];
		};

		// Act
		(DeviceTypeDetectionResult result, _) = await DetectAsync(transport);

		// Assert
		Assert.Empty(result.Candidates);
		Assert.Null(result.BestMatch);
		Assert.DoesNotContain(result.Candidates, static candidate => candidate.DeviceType == "linux");
	}

	#endregion

	#region Every platform

	/// <summary>
	/// Verifies, for the device of every platform that carries signatures, that detection reports exactly that platform with its accuracy, as the only candidate (a Huawei VRP version 8 device also matches the
	/// signature of the platform it derives from, with a lower accuracy).
	/// </summary>
	/// <param name="index">The position of the device.</param>
	/// <param name="platform">The platform, for the name of the row.</param>
	[Theory]
	[MemberData(nameof(DeviceIndexes))]
	public async Task Detect_ForTheDeviceOfEveryPlatform_ReportsThatPlatform(int index, string platform)
	{
		// Arrange
		DetectionDevice device = DetectionDevices.All[index];

		// Act
		(DeviceTypeDetectionResult result, _) = await DetectAsync(device, withBanner: false);

		// Assert
		Assert.Equal(platform, result.BestMatch);
		Assert.Equal(device.ExpectedAccuracy, result.BestAccuracy);
		Assert.False(result.IsTie);
		Assert.All(result.Candidates, candidate => Assert.True(candidate.DeviceType == platform || (platform == "huawei_vrpv8" && candidate.DeviceType == "huawei")));
	}

	/// <summary>
	/// Verifies that a Huawei VRP version 8 device is ranked first and the VRP platform it derives from second, with their own accuracies.
	/// </summary>
	[Fact]
	public async Task Detect_ForAHuaweiVrpV8Device_RanksV8BeforeTheVrpPlatform()
	{
		// Arrange
		DetectionDevice device = DetectionDevices.Of("huawei_vrpv8");

		// Act
		(DeviceTypeDetectionResult result, _) = await DetectAsync(device, withBanner: false);

		// Assert
		Assert.Equal([new DeviceTypeMatch("huawei_vrpv8", 90), new DeviceTypeMatch("huawei", 75)], result.Candidates);
	}

	/// <summary>
	/// Verifies, for the device of every platform and with the platform hinted, that detection only sends the read-only commands of the signatures and the session setup of the hinted platform, and never a line
	/// that enters the configuration, commits, saves, or changes the privilege of any platform.
	/// </summary>
	/// <param name="index">The position of the device.</param>
	/// <param name="platform">The platform, for the name of the row.</param>
	[Theory]
	[MemberData(nameof(DeviceIndexes))]
	public async Task Detect_ForTheDeviceOfEveryPlatform_NeverWritesAConfigurationCommand(int index, string platform)
	{
		// Arrange
		DetectionDevice device = DetectionDevices.All[index];
		HashSet<string> forbidden = WritingCommands();
		HashSet<string> allowed = [.. SignatureCommands(), .. AllDrivers.Registry.Resolve(platform).Platform.Setup.Select(static step => step.Command)];

		// Act
		(_, ScriptedDeviceTransport hinted) = await DetectAsync(device, withBanner: false, hint: platform);
		(_, ScriptedDeviceTransport unhinted) = await DetectAsync(device, withBanner: false);

		// Assert
		string[] lines = [.. Sent(hinted).Concat(Sent(unhinted)).Select(static write => write.TrimEnd('\r', '\n'))];
		Assert.NotEmpty(lines);
		Assert.All(lines, line => Assert.Contains(line, allowed));
		Assert.All(lines, line => Assert.DoesNotContain(line, forbidden));
	}

	/// <summary>
	/// Verifies that the commands the signatures send are the same for every platform of the registry: no configuration, commit, save or privilege command of any platform is among them.
	/// </summary>
	[Fact]
	public void SignatureCommands_OfEveryBuiltInPlatform_AreNotWritingCommands()
	{
		// Arrange
		HashSet<string> forbidden = WritingCommands();

		// Act
		HashSet<string> commands = SignatureCommands();

		// Assert
		Assert.NotEmpty(commands);
		Assert.Empty(commands.Intersect(forbidden));
	}

	#endregion

	#region The hint

	/// <summary>
	/// Verifies that a hinted platform has its session setup sent before the first probe, and its own command probed before the others.
	/// </summary>
	[Fact]
	public async Task Detect_WithAHint_SendsTheSetupOfThePlatformFirstAndProbesItsCommandFirst()
	{
		// Arrange
		DetectionDevice device = DetectionDevices.Of("huawei");

		// Act
		(DeviceTypeDetectionResult result, ScriptedDeviceTransport transport) = await DetectAsync(device, withBanner: false, hint: "huawei");

		// Assert
		Assert.Equal(["screen-length 0 temporary\n", "display version\n"], Sent(transport).Take(2));
		Assert.Equal("huawei", result.BestMatch);
	}

	/// <summary>
	/// Verifies that a hint that is not a platform of the registry, or is the generic platform, sends no setup and changes nothing.
	/// </summary>
	/// <param name="hint">The hint.</param>
	[Theory]
	[InlineData("no_such_platform")]
	[InlineData("generic")]
	[InlineData("")]
	public async Task Detect_WithAHintThatIsNotAPlatformWithSetup_SendsNoSetup(string hint)
	{
		// Arrange
		DetectionDevice device = DetectionDevices.Of("huawei");

		// Act
		(_, ScriptedDeviceTransport transport) = await DetectAsync(device, withBanner: false, hint: hint);

		// Assert
		Assert.DoesNotContain("screen-length 0 temporary\n", Sent(transport));
		Assert.Equal("show version\n", Sent(transport)[0]);
	}

	/// <summary>
	/// Verifies that a hinted platform whose banner names it needs no setup either: the banner ends detection before anything is sent.
	/// </summary>
	[Fact]
	public async Task Detect_WithAHintAndABanner_SendsNothing()
	{
		// Arrange
		ScriptedDeviceTransport transport = DetectionDevices.Frr.Attach(_time);

		// Act
		(DeviceTypeDetectionResult result, _) = await DetectAsync(transport, hint: "frr");

		// Assert
		Assert.Equal("frr", result.BestMatch);
		Assert.Empty(Sent(transport));
	}

	#endregion

	#region fixed messages

	/// <summary>
	/// Verifies, for detection: a device that prints text that looks like a secret and then closes the connection ends the detection with a failure whose message, rendered form and data carry nothing the device
	/// printed.
	/// </summary>
	[Fact]
	public async Task DetectionFailure_NoDeviceText()
	{
		// Arrange
		const string SECRET = "hunter2-device-secret";
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time, "\r\nadmin@n1:~$ ").Emit($"enable password {SECRET}\r\nadmin@n1:~$ ");
		transport.Responder = write =>
		{
			if (write.TrimEnd() != "show version")
			{
				return null;
			}

			transport.Close();
			return [new ScriptChunk($"show version\r\n% password is {SECRET}\r\n")];
		};

		// Act
		Exception? failure = await Record.ExceptionAsync(() => DetectAsync(transport));

		// Assert
		DeviceReadException read = Assert.IsType<DeviceReadException>(failure);
		Assert.DoesNotContain(SECRET, read.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, read.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, string.Join(' ', read.Data.Values.Cast<object?>().Select(static value => value?.ToString())), StringComparison.Ordinal);
	}

	#endregion

	// The generic driver presses Enter once when the session opens; every line after it was written by detection.
	private static List<string> Sent(ScriptedDeviceTransport transport)
	{
		Assert.Equal("\n", transport.Writes[0]);
		return [.. transport.Writes.Skip(1)];
	}

	private static HashSet<string> SignatureCommands() =>
		[.. RegisteredPlatforms().SelectMany(static platform => platform.Detection).Where(static signature => signature.Source == DetectionSource.Command).Select(static signature => signature.Command)];

	private static HashSet<string> WritingCommands()
	{
		HashSet<string> commands = [];
		foreach (PlatformDescriptor platform in RegisteredPlatforms())
		{
			AddIfSet(commands, platform.Config?.EnterCommand);
			AddIfSet(commands, platform.Config?.ExitCommand);
			AddIfSet(commands, platform.Commit.Command);
			AddIfSet(commands, platform.Commit.DiscardCommand);
			AddIfSet(commands, platform.Save?.Command);
			AddIfSet(commands, platform.Enable?.Command);
			AddIfSet(commands, platform.Enable?.ExitCommand);
		}

		return commands;
	}

	private static void AddIfSet(HashSet<string> commands, string? command)
	{
		if (!string.IsNullOrWhiteSpace(command))
		{
			_ = commands.Add(command);
		}
	}

	private static IEnumerable<PlatformDescriptor> RegisteredPlatforms() =>
		AllDrivers.Registry.DeviceTypes.Select(static key => AllDrivers.Registry.Resolve(key).Platform).DistinctBy(static platform => platform.Name);
}
