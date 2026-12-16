// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Detection;

public sealed partial class SignatureDeviceTypeDetectorTests
{
	#region Ties and the limits

	/// <summary>
	/// Verifies that two platforms whose signatures match with the same accuracy are both reported, in the order of their names, and that the result says it is a tie.
	/// </summary>
	[Fact]
	public async Task Detect_WhenTwoPlatformsMatchEqually_ReportsATieInTheOrderOfTheNames()
	{
		// Arrange
		DetectionSignature signature = new() { Command = "show version", Pattern = "Acme OS", Priority = 90 };
		PlatformDescriptor beta = VendorDescriptors.Linux() with { Name = "beta_os", Detection = [signature] };
		PlatformDescriptor alpha = VendorDescriptors.Linux() with { Name = "alpha_os", Detection = [signature] };
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder()
			.Add("beta_os", () => new DescriptorDriver(beta))
			.Add("alpha_os", () => new DescriptorDriver(alpha))
			.Build();
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time).Emit("host$ ");
		transport.Responder = static write => [new ScriptChunk(write.TrimEnd() + "\r\nAcme OS 1.0\r\nhost$ ")];

		// Act
		(DeviceTypeDetectionResult result, _) = await DetectAsync(transport, registry: registry);

		// Assert
		Assert.True(result.IsTie);
		Assert.Equal([new DeviceTypeMatch("alpha_os", 90), new DeviceTypeMatch("beta_os", 90)], result.Candidates);
		Assert.Equal("alpha_os", result.BestMatch);
	}

	/// <summary>
	/// Verifies that the reply to a command the device does not know is not judged, even when the error quotes the text of a signature: a hint that names the platform of another device scores nothing.
	/// </summary>
	[Fact]
	public async Task Detect_WhenAnErrorReplyQuotesASignature_ScoresNothing()
	{
		// Arrange
		DetectionDevice device = DetectionDevices.Of("linux") with { Unknown = "% Invalid input detected: try this on a device that prints Cisco IOS Software" };

		// Act
		(DeviceTypeDetectionResult result, _) = await DetectAsync(device, withBanner: false);

		// Assert
		Assert.Equal([new DeviceTypeMatch("linux", 75)], result.Candidates);
	}

	/// <summary>
	/// Verifies that a banner that arrives in the reply to a command (the CLI printed it after the first prompt) still names the platform.
	/// </summary>
	[Fact]
	public async Task Detect_WhenTheBannerArrivesInTheReplyToACommand_StillRecognizesThePlatform()
	{
		// Arrange
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time, "\r\nadmin@n1:~$ ").Emit("Last login: Sun Oct 25 04:43:30 2026 from 192.0.2.1\r\n\r\nadmin@n1:~$ ");
		transport.Responder = static write => write.TrimEnd() == "show version" ? [new ScriptChunk(write.TrimEnd() + "\r\nWelcome to VyOS!\r\n\r\nadmin@n1:~$ ")] : null;

		// Act
		(DeviceTypeDetectionResult result, ScriptedDeviceTransport sent) = await DetectAsync(transport);

		// Assert
		Assert.Equal("vyos", result.BestMatch);
		Assert.Equal(["show version\n"], Sent(sent));
	}

	/// <summary>
	/// Verifies, for VyOS whose pager leaves terminal escapes in the reply: the reply is judged without them.
	/// </summary>
	[Fact]
	public async Task DetectVyos_WhenTheReplyCarriesPagerEscapes_IsStillRecognized()
	{
		// Arrange
		DetectionDevice device = DetectionDevices.Vyos with
		{
			Replies = new Dictionary<string, string> { ["show version"] = "\u001b[?1h\u001b=\r\n\u001b[1mVersion:\u001b[m          VyOS 2026.03\u001b[m\r\nRelease train:    circinus\u001b[m" },
		};

		// Act
		(DeviceTypeDetectionResult result, _) = await DetectAsync(device, withBanner: false);

		// Assert
		Assert.Equal(["vyos"], result.Candidates.Select(static candidate => candidate.DeviceType));
	}

	/// <summary>
	/// Verifies that the removal of escape sequences ends with the detection: the session reads as it did before.
	/// </summary>
	[Fact]
	public async Task Detect_WhenItEnds_PutsTheEscapeSequenceSettingBack()
	{
		// Arrange
		ScriptedDeviceTransport transport = DetectionDevices.Linux.Attach(_time, withBanner: false);
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		bool before = session.StripEscapeSequences;

		// Act
		_ = await new SignatureDeviceTypeDetector(AllDrivers.Registry, _time).DetectAsync(session, null, new DeviceTypeDetectionOptions(), Ct);

		// Assert
		Assert.False(before);
		Assert.False(session.StripEscapeSequences);
	}

	/// <summary>
	/// Verifies that platforms whose signatures match with the same accuracy are ranked by name whatever the order of their commands is.
	/// </summary>
	[Fact]
	public async Task Detect_WhenTiedPlatformsAnswerDifferentCommands_RanksThemByName()
	{
		// Arrange
		PlatformDescriptor alpha = VendorDescriptors.Linux() with { Name = "alpha_os", Detection = [new DetectionSignature { Command = "show zeta", Pattern = "Zeta OS", Priority = 80 }] };
		PlatformDescriptor beta = VendorDescriptors.Linux() with { Name = "beta_os", Detection = [new DetectionSignature { Command = "show abc", Pattern = "Abc OS", Priority = 80 }] };
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder()
			.Add("beta_os", () => new DescriptorDriver(beta))
			.Add("alpha_os", () => new DescriptorDriver(alpha))
			.Build();
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time).Emit("host$ ");
		transport.Responder = static write => [new ScriptChunk(write.TrimEnd() + "\r\nZeta OS and Abc OS\r\nhost$ ")];

		// Act
		(DeviceTypeDetectionResult result, _) = await DetectAsync(transport, registry: registry);

		// Assert
		Assert.Equal(["alpha_os", "beta_os"], result.Candidates.Select(static candidate => candidate.DeviceType));
	}

	/// <summary>
	/// Verifies, for a reply that carries a line about Linux without being the reply of the Linux command: the table of <c>show version</c> of SR Linux (<c>OS : SR Linux</c>) lands in the reply to <c>uname -a</c>.
	/// The Linux signature matches the line of <c>uname</c> that begins with the kernel name, not the word anywhere, so nothing is reported.
	/// </summary>
	[Fact]
	public async Task DetectSrl_WhenTheTableOfShowVersionLandsInTheReplyOfUname_DoesNotReportLinux()
	{
		// Arrange
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time, DetectionDevices.Srl.Prompt).Emit(DetectionDevices.Srl.Prompt);
		transport.Responder = static write => write.TrimEnd() == "uname -a"
			? [new ScriptChunk("uname -a\r\n" + DetectionDevices.Srl.Replies["show version"] + "\r\n" + DetectionDevices.Srl.Prompt)]
			: [new ScriptChunk(write.TrimEnd() + "\r\n" + DetectionDevices.Srl.Prompt)];

		// Act
		(DeviceTypeDetectionResult result, _) = await DetectAsync(transport);

		// Assert
		Assert.Empty(result.Candidates);
	}

	/// <summary>
	/// Verifies that the result of a single candidate or of none is no tie.
	/// </summary>
	[Fact]
	public void IsTie_ForNoCandidateOrOne_IsFalse()
	{
		// Arrange
		DeviceTypeDetectionResult none = new([], null, 0);
		DeviceTypeDetectionResult one = new([new DeviceTypeMatch("linux", 75)], "linux", 75);
		DeviceTypeDetectionResult two = new([new DeviceTypeMatch("linux", 75), new DeviceTypeMatch("vyos", 90)], "linux", 75);

		// Act / Assert
		Assert.False(none.IsTie);
		Assert.False(one.IsTie);
		Assert.False(two.IsTie);
	}

	/// <summary>
	/// Verifies that a probe that gets no reply is judged as no match and detection goes on: the first command is silent, the second is answered, and the session is still usable afterwards, so an exception that leaves an operation
	/// does not poison the session.
	/// </summary>
	[Fact]
	public async Task Detect_WhenAProbeGetsNoReply_GoesOnAndLeavesTheSessionUsable()
	{
		// Arrange
		DetectionDevice device = DetectionDevices.Of("huawei");
		ScriptedDeviceTransport transport = device.Attach(_time, withBanner: false);
		Func<string, IReadOnlyList<ScriptChunk>?> answer = transport.Responder!;
		transport.Responder = write => write.TrimEnd() == "show version" ? [] : answer(write);
		DeviceTypeDetectionOptions options = new() { ProbeTimeout = TimeSpan.FromSeconds(2) };
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		SignatureDeviceTypeDetector detector = new(AllDrivers.Registry, _time);

		// Act
		DeviceTypeDetectionResult result = await detector.DetectAsync(session, hintedDeviceType: null, options, Ct);
		CommandResult after = await session.SendCommandAsync("display version", cancellationToken: Ct);

		// Assert
		Assert.Equal("huawei", result.BestMatch);
		Assert.True(session.IsShellStateKnown);
		Assert.Contains("V200R010C10SPC800", after.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a device that never answers costs no more than the total time: the probes that are left are not sent, nothing is thrown, and the result is empty.
	/// </summary>
	[Fact]
	public async Task Detect_WhenTheDeviceIsSilent_StopsAtTheTotalTimeout()
	{
		// Arrange
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time);
		transport.Responder = static _ => [];
		DeviceTypeDetectionOptions options = new() { TotalTimeout = TimeSpan.FromSeconds(8), ProbeTimeout = TimeSpan.FromSeconds(5) };
		TimeSpan before = _time.Elapsed;

		// Act
		(DeviceTypeDetectionResult result, _) = await DetectAsync(transport, options: options);

		// Assert
		Assert.Empty(result.Candidates);
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(10));
		Assert.True(Sent(transport).Count < 5);
	}

	/// <summary>
	/// Verifies that a reply longer than the limit is cut and judged as far as it goes, and does not fail detection: a signature that stands behind the limit is not seen, and the run goes on to the next command.
	/// </summary>
	[Fact]
	public async Task Detect_WhenAReplyIsLongerThanTheLimit_JudgesWhatItReadAndGoesOn()
	{
		// Arrange
		DetectionDevice device = DetectionDevices.Of("huawei");
		ScriptedDeviceTransport transport = device.Attach(_time, withBanner: false);
		Func<string, IReadOnlyList<ScriptChunk>?> answer = transport.Responder!;
		transport.Responder = write => write.TrimEnd() == "show version" ? [new ScriptChunk(new string('x', 5000) + "\r\nCisco IOS Software\r\n" + device.Prompt)] : answer(write);
		DeviceTypeDetectionOptions options = new() { MaxProbeOutputLength = 2048 };

		// Act
		(DeviceTypeDetectionResult result, _) = await DetectAsync(transport, options: options);

		// Assert
		Assert.Equal([new DeviceTypeMatch("huawei", 75)], result.Candidates);
	}

	/// <summary>
	/// Verifies that cancelling the token ends detection with the cancellation and not with a result.
	/// </summary>
	[Fact]
	public async Task Detect_WhenCancelled_Throws()
	{
		// Arrange
		ScriptedDeviceTransport transport = DetectionDevices.Linux.Attach(_time, withBanner: false);
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		SignatureDeviceTypeDetector detector = new(AllDrivers.Registry, _time);
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act / Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => detector.DetectAsync(session, null, new DeviceTypeDetectionOptions(), cancelled.Token));
	}

	/// <summary>
	/// Verifies that missing arguments are refused.
	/// </summary>
	[Fact]
	public async Task Constructor_AndDetect_RefuseMissingArguments()
	{
		// Arrange
		await using DeviceSession session = await TestSessions.OpenAsync("generic", DetectionDevices.Linux.Attach(_time), _time);
		SignatureDeviceTypeDetector detector = new(AllDrivers.Registry, _time);

		// Act / Assert
		Assert.Throws<ArgumentNullException>(() => new SignatureDeviceTypeDetector(null!));
		await Assert.ThrowsAsync<ArgumentNullException>(() => detector.DetectAsync(null!, null, new DeviceTypeDetectionOptions(), Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(() => detector.DetectAsync(session, null, null!, Ct));
	}

	#endregion
}
