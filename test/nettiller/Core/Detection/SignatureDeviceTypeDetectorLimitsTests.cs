// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Detection;

/// <summary>
/// Tests of the clock and the limits of <see cref="SignatureDeviceTypeDetector"/>: the default when no clock is given, the quiet period and the probe timeout (and what leaving them out means), a reply that begins with
/// blank lines, a reply that already holds what is looked for, and the total time running out before the setup of a hinted platform.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SignatureDeviceTypeDetectorLimitsTests
{
	private const string ACME = "acme_os";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Gets the quiet periods in milliseconds (none means the default of the detector) and the time a read that already holds what is looked for takes after the command was written.</summary>
	public static TheoryData<int?, int> QuietPeriods => new()
	{
		{ null, 500 },
		{ 100, 100 },
		{ 250, 250 },
	};

	/// <summary>Gets the probe timeouts in seconds (none, and zero, mean the default of 10 seconds) and the time a silent device costs: the wait of the login, which is at most 5 seconds, and the wait of the one probe.</summary>
	public static TheoryData<int?, int> ProbeTimeouts => new()
	{
		{ null, 15 },
		{ 0, 15 },
		{ 2, 4 },
	};

	private static DeviceDriverRegistry AcmeRegistry()
	{
		DetectionSignature signature = new() { Command = "show version", Pattern = "Acme OS", Priority = 90 };
		PlatformDescriptor acme = VendorDescriptors.Linux() with { Name = ACME, Detection = [signature] };
		return DeviceDriverRegistry.CreateEmptyBuilder().Add(ACME, () => new DescriptorDriver(acme)).Build();
	}

	private async Task<DeviceTypeDetectionResult> DetectAsync(ScriptedDeviceTransport transport, DeviceDriverRegistry registry, DeviceTypeDetectionOptions options, string? hint = null, TimeProvider? clock = null)
	{
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		SignatureDeviceTypeDetector detector = new(registry, clock ?? _time);
		return await detector.DetectAsync(session, hint, options, Ct);
	}

	private static List<string> Sent(ScriptedDeviceTransport transport)
	{
		Assert.Equal("\n", transport.Writes[0]);
		return [.. transport.Writes.Skip(1)];
	}

	/// <summary>
	/// Verifies that a detector built without a clock does not need one: the banner of a device names it, and nothing is sent. The reading of the clock is not observable here, because the banner needs no waiting; the test
	/// shows that the default of the clock is a clock that works.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Detect_WithoutATimeProvider_DoesNotRequireOne()
	{
		// Arrange
		ScriptedDeviceTransport transport = DetectionDevices.Frr.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		SignatureDeviceTypeDetector detector = new(AllDrivers.Registry);

		// Act
		DeviceTypeDetectionResult result = await detector.DetectAsync(session, null, new DeviceTypeDetectionOptions(), Ct);

		// Assert
		Assert.Equal("frr", result.BestMatch);
		Assert.Equal(90, result.BestAccuracy);
		Assert.Empty(Sent(transport));
	}

	/// <summary>
	/// Verifies that the quiet period of the options is the quiet period of the read, and that none means the default of 500 milliseconds: a reply that already holds what is looked for ends the read when the device has been
	/// quiet for that long, and not at the wait for a prompt.
	/// </summary>
	/// <param name="quietMilliseconds">The quiet period in milliseconds, or <see langword="null"/> for none.</param>
	/// <param name="expectedMilliseconds">The time between the write of the command and the end of detection.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(QuietPeriods))]
	public async Task Detect_WhenTheReplyAlreadyHoldsTheSignature_EndsTheReadAtTheQuietPeriod(int? quietMilliseconds, int expectedMilliseconds)
	{
		// Arrange
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time).Emit("host$ ");
		TimeSpan written = TimeSpan.Zero;
		transport.Responder = write =>
		{
			if (write.TrimEnd() != "show version")
			{
				return null;
			}

			written = _time.Elapsed;
			return [new ScriptChunk("show version\r\nAcme OS 1.0\r\n")];
		};
		DeviceTypeDetectionOptions options = new() { QuietPeriod = quietMilliseconds is { } milliseconds ? TimeSpan.FromMilliseconds(milliseconds) : null };
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		SignatureDeviceTypeDetector detector = new(AcmeRegistry(), _time);

		// Act
		DeviceTypeDetectionResult result = await detector.DetectAsync(session, null, options, Ct);
		TimeSpan taken = _time.Elapsed - written;

		// Assert
		Assert.Equal(ACME, result.BestMatch);
		Assert.Equal(["show version\n"], Sent(transport));
		Assert.InRange(taken, TimeSpan.FromMilliseconds(expectedMilliseconds), TimeSpan.FromMilliseconds(expectedMilliseconds + 50));
	}

	/// <summary>
	/// Verifies the probe timeout of the options: a device that never answers costs the wait of the login and the wait of the probe, each at most the probe timeout, and a probe timeout of none or zero is the default of
	/// 10 seconds.
	/// </summary>
	/// <param name="probeSeconds">The probe timeout in seconds, or <see langword="null"/> for none.</param>
	/// <param name="expectedSeconds">The time a silent device costs.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(ProbeTimeouts))]
	public async Task Detect_WhenTheDeviceIsSilent_WaitsAtMostTheProbeTimeoutForEachRead(int? probeSeconds, int expectedSeconds)
	{
		// Arrange
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time);
		transport.Responder = static _ => [];
		DeviceTypeDetectionOptions options = new() { ProbeTimeout = probeSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : null };
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		SignatureDeviceTypeDetector detector = new(AcmeRegistry(), _time);
		TimeSpan before = _time.Elapsed;

		// Act
		DeviceTypeDetectionResult result = await detector.DetectAsync(session, null, options, Ct);
		TimeSpan taken = _time.Elapsed - before;

		// Assert
		Assert.Empty(result.Candidates);
		Assert.Equal(["show version\n"], Sent(transport));
		Assert.InRange(taken, TimeSpan.FromSeconds(expectedSeconds), TimeSpan.FromSeconds(expectedSeconds + 1));
	}

	/// <summary>
	/// Verifies that a reply of blank lines is not taken for a complete reply: it does not end like a prompt, so the read goes on until the device prints the text that names the platform.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Detect_WhenTheReplyBeginsWithBlankLines_ReadsOnUntilTheDevicePrintsText()
	{
		// Arrange
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time).Emit("host$ ");
		transport.Responder = static write => write.TrimEnd() == "show version"
			? [new ScriptChunk("\r\n"), new ScriptChunk("Acme OS 1.0\r\nhost$ ", TimeSpan.FromMilliseconds(800))]
			: null;

		// Act
		DeviceTypeDetectionResult result = await DetectAsync(transport, AcmeRegistry(), new DeviceTypeDetectionOptions());

		// Assert
		Assert.Equal([new DeviceTypeMatch(ACME, 90)], result.Candidates);
		Assert.Equal(["show version\n"], Sent(transport));
	}

	/// <summary>
	/// Verifies that detection sends nothing once the total time is spent, not even the session setup of the hinted platform: the time ran out while the login was read, so the setup and the probes are skipped and the
	/// result is empty.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Detect_WhenTheTotalTimeRunsOutDuringTheLogin_SendsNeitherTheSetupNorAProbe()
	{
		// Arrange
		ScriptedDeviceTransport transport = DetectionDevices.Of("huawei").Attach(_time, withBanner: false);
		DeviceTypeDetectionOptions options = new() { TotalTimeout = TimeSpan.FromSeconds(1) };
		SteppingTimeProvider clock = new(TimeSpan.FromSeconds(1));

		// Act
		DeviceTypeDetectionResult result = await DetectAsync(transport, AllDrivers.Registry, options, hint: "huawei", clock: clock);

		// Assert
		Assert.Empty(result.Candidates);
		Assert.Empty(Sent(transport));
	}

	/// <summary>
	/// Verifies that the same device with time to spare gets the session setup of the hinted platform first, so that the test above proves the total time and not the hint. It is the control of that test: the hint
	/// and the setup it sends are also covered by the tests of the hint in the tests of the detector.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Detect_WhenTheTotalTimeIsNotSpent_SendsTheSetupOfTheHintedPlatformFirst()
	{
		// Arrange
		ScriptedDeviceTransport transport = DetectionDevices.Of("huawei").Attach(_time, withBanner: false);

		// Act
		DeviceTypeDetectionResult result = await DetectAsync(transport, AllDrivers.Registry, new DeviceTypeDetectionOptions(), hint: "huawei");

		// Assert
		Assert.Equal("huawei", result.BestMatch);
		Assert.Equal("screen-length 0 temporary\n", Sent(transport)[0]);
	}

	/// <summary>A clock that moves on by a fixed step each time it is read, so that a run which reads it spends time without waiting for it.</summary>
	/// <param name="step">The time that passes at each reading.</param>
	private sealed class SteppingTimeProvider(TimeSpan step) : TimeProvider
	{
		private long _ticks;

		public override long TimestampFrequency => TimeSpan.TicksPerSecond;

		public override long GetTimestamp()
		{
			_ticks += step.Ticks;
			return _ticks;
		}
	}
}
