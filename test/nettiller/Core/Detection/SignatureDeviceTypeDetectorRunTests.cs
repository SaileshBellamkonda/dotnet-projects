// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Detection;

/// <summary>
/// Tests of when <see cref="SignatureDeviceTypeDetector"/> stops sending, and of the reply it judges for each command: the one that follows the echo of that command.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SignatureDeviceTypeDetectorRunTests
{
	private const string PROMPT = "host$ ";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	// "show alpha" holds the highest priority, so it goes first; "show beta" is the command of the third platform.
	private static DeviceDriverRegistry Registry(params DetectionSignature[] extra)
	{
		PlatformDescriptor alpha = VendorDescriptors.Linux() with { Name = "alpha_os", Detection = [new DetectionSignature { Command = "show alpha", Pattern = "Alpha OS", Priority = 90 }, .. extra] };
		PlatformDescriptor other = VendorDescriptors.Linux() with { Name = "other_os", Detection = [new DetectionSignature { Command = "show alpha", Pattern = "Other OS", Priority = 60 }] };
		PlatformDescriptor beta = VendorDescriptors.Linux() with { Name = "beta_os", Detection = [new DetectionSignature { Command = "show beta", Pattern = "Beta OS", Priority = 80 }] };
		return DeviceDriverRegistry.CreateEmptyBuilder()
			.Add("alpha_os", () => new DescriptorDriver(alpha))
			.Add("other_os", () => new DescriptorDriver(other))
			.Add("beta_os", () => new DescriptorDriver(beta))
			.Build();
	}

	private ScriptedDeviceTransport Device(string login, Func<string, string> answer)
	{
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time).Emit(login);
		transport.Responder = write => write == "\n" ? null : [new ScriptChunk(answer(write.TrimEnd('\n')))];
		return transport;
	}

	private async Task<DeviceTypeDetectionResult> DetectAsync(ScriptedDeviceTransport transport, DeviceDriverRegistry registry, DeviceTypeDetectionOptions? options = null)
	{
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		SignatureDeviceTypeDetector detector = new(registry, _time);
		return await detector.DetectAsync(session, null, options ?? new DeviceTypeDetectionOptions(), Ct);
	}

	private static string Reply(string command, string output) => $"{command}\r\n{output}\r\n{PROMPT}";

	/// <summary>Verifies that a run stops once a platform has reached the early-stop accuracy, and goes on below it.</summary>
	/// <param name="threshold">The early-stop accuracy.</param>
	/// <param name="expected">The lines written after the session opened, separated by semicolons.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(90, "show alpha")]
	[InlineData(91, "show alpha;show beta")]
	public async Task Detect_WhenACommandReachesTheEarlyStopAccuracy_SendsNothingMore(int threshold, string expected)
	{
		// Arrange
		ScriptedDeviceTransport transport = Device(PROMPT, static command => Reply(command, "Alpha OS and Other OS"));

		// Act
		DeviceTypeDetectionResult result = await DetectAsync(transport, Registry(), new DeviceTypeDetectionOptions { EarlyStopAccuracy = threshold });

		// Assert
		Assert.Equal(expected, string.Join(';', transport.Writes.Skip(1).Select(static write => write.TrimEnd('\n'))));
		Assert.Equal([new DeviceTypeMatch("alpha_os", 90), new DeviceTypeMatch("other_os", 60)], result.Candidates);
	}

	/// <summary>Verifies that the commands go out by the highest priority of their signatures and then by their text, however many platforms use one.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Detect_WhenNothingMatches_SendsTheCommandsByTheirHighestPriorityAndThenByText()
	{
		// Arrange
		ScriptedDeviceTransport transport = Device(PROMPT, static command => Reply(command, "nothing"));
		DeviceDriverRegistry registry = Registry(
			new DetectionSignature { Command = "show zeta", Pattern = "Zeta OS", Priority = 95 },
			new DetectionSignature { Command = "show gamma", Pattern = "Gamma OS", Priority = 80 });

		// Act
		_ = await DetectAsync(transport, registry);

		// Assert: "show alpha" has two platforms but its highest priority, 90, comes after 95, and the two commands at 80 go by text.
		Assert.Equal(["show zeta", "show alpha", "show beta", "show gamma"], transport.Writes.Skip(1).Select(static write => write.TrimEnd('\n')));
	}

	/// <summary>Verifies that <c>show version</c> goes out before a command of a higher priority.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Detect_WhenASignatureUsesShowVersion_SendsItFirst()
	{
		// Arrange
		ScriptedDeviceTransport transport = Device(PROMPT, static command => Reply(command, "nothing"));
		DeviceDriverRegistry registry = Registry(new DetectionSignature { Command = "show version", Pattern = "Version OS", Priority = 10 });

		// Act
		_ = await DetectAsync(transport, registry);

		// Assert
		Assert.Equal(["show version", "show alpha", "show beta"], transport.Writes.Skip(1).Select(static write => write.TrimEnd('\n')));
	}

	/// <summary>Verifies that with the default options a match of a specific signature ends the run and a match of a shared one does not.</summary>
	/// <param name="reply">What the first command answers.</param>
	/// <param name="expected">The lines written after the session opened, separated by semicolons.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("Alpha OS", "show alpha")]
	[InlineData("Other OS", "show alpha;show beta")]
	public async Task Detect_WithTheDefaultOptions_StopsAtNinety(string reply, string expected)
	{
		// Arrange
		ScriptedDeviceTransport transport = Device(PROMPT, command => Reply(command, command == "show alpha" ? reply : "nothing"));

		// Act
		_ = await DetectAsync(transport, Registry());

		// Assert
		Assert.Equal(expected, string.Join(';', transport.Writes.Skip(1).Select(static write => write.TrimEnd('\n'))));
	}

	/// <summary>Verifies that a greeting that reaches the early-stop accuracy leaves nothing to send.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Detect_WhenTheGreetingReachesTheEarlyStopAccuracy_SendsNothing()
	{
		// Arrange
		ScriptedDeviceTransport transport = Device("Welcome to Alpha\r\n" + PROMPT, static command => Reply(command, "Alpha OS"));
		DeviceDriverRegistry registry = Registry(new DetectionSignature { Source = DetectionSource.LoginText, Pattern = "Welcome to Alpha", Priority = 80 });

		// Act
		DeviceTypeDetectionResult result = await DetectAsync(transport, registry, new DeviceTypeDetectionOptions { EarlyStopAccuracy = 80 });

		// Assert
		Assert.Equal(["\n"], transport.Writes);
		Assert.Equal([new DeviceTypeMatch("alpha_os", 80)], result.Candidates);
	}

	/// <summary>Verifies that what a device prints before the echo of a command, such as the late output of an earlier one, is not judged as the reply of that command.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Detect_WhenTextPrecedesTheEcho_DoesNotJudgeItAsTheReply()
	{
		// Arrange
		ScriptedDeviceTransport transport = Device(PROMPT, static command => command == "show beta" ? "Beta OS\r\n" + Reply(command, "nothing") : Reply(command, "nothing"));

		// Act
		DeviceTypeDetectionResult result = await DetectAsync(transport, Registry());

		// Assert
		Assert.Empty(result.Candidates);
	}

	/// <summary>Verifies that the output below a repaint of an earlier command belongs to that command, up to the echo of the command that is waited for.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Detect_WhenAnEarlierCommandIsRepainted_DoesNotJudgeItsOutputForTheLaterOne()
	{
		// Arrange
		ScriptedDeviceTransport transport = Device(
			PROMPT,
			static command => command == "show beta" ? $"show beta\r\n{PROMPT}show alpha\r\nBeta OS\r\n{PROMPT}" : Reply(command, "nothing"));

		// Act
		DeviceTypeDetectionResult result = await DetectAsync(transport, Registry());

		// Assert
		Assert.Empty(result.Candidates);
	}

	/// <summary>Verifies that a device that echoes nothing is still judged while every earlier exchange ended at a prompt.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Detect_WhenTheDeviceEchoesNothing_JudgesTheReplies()
	{
		// Arrange
		ScriptedDeviceTransport transport = Device(PROMPT, static command => command == "show beta" ? "Beta OS\r\n" + PROMPT : "nothing\r\n" + PROMPT);

		// Act
		DeviceTypeDetectionResult result = await DetectAsync(transport, Registry());

		// Assert
		Assert.Equal([new DeviceTypeMatch("beta_os", 80)], result.Candidates);
	}

	/// <summary>Verifies that what a device prints between the write of the first command and its echo is not judged as the reply, even after a quiet period: a notice behind a drawn prompt.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Detect_WhenANoticeArrivesAQuietPeriodBeforeTheFirstEcho_DoesNotJudgeIt()
	{
		// Arrange
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time).Emit(PROMPT);
		transport.Responder = static write => write.TrimEnd('\n') switch
		{
			"" => null,
			"show alpha" => [new ScriptChunk(PROMPT), new ScriptChunk("\r\nAlpha OS update is available\r\n", TimeSpan.FromSeconds(1)), new ScriptChunk(Reply("show alpha", "nothing"), TimeSpan.FromSeconds(2))],
			string command => [new ScriptChunk(Reply(command, "nothing"))],
		};

		// Act
		DeviceTypeDetectionResult result = await DetectAsync(transport, Registry());

		// Assert
		Assert.Empty(result.Candidates);
	}

	/// <summary>Verifies, for a device that echoes nothing, that a reply whose read ran out of time is not judged again as the reply of the next command.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Detect_WhenAReadWithoutAnEchoRunsOutOfTime_DoesNotJudgeItsTextForTheNextCommand()
	{
		// Arrange: the reply ends at a prompt 0.2 s before the probe timeout, so the quiet period does not pass.
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time).Emit(PROMPT);
		transport.Responder = static write => write.TrimEnd('\n') switch
		{
			"" => null,
			"show alpha" => [new ScriptChunk("Beta OS\r\n" + PROMPT, TimeSpan.FromSeconds(1.8))],
			_ => [new ScriptChunk("nothing\r\n" + PROMPT)],
		};

		// Act
		DeviceTypeDetectionResult result = await DetectAsync(transport, Registry(), new DeviceTypeDetectionOptions { ProbeTimeout = TimeSpan.FromSeconds(2) });

		// Assert
		Assert.Empty(result.Candidates);
	}

	/// <summary>Verifies, for a device that echoes nothing, that a login text whose read ran out of time is not judged again as the reply of the first command.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Detect_WhenTheLoginReadRunsOutOfTime_DoesNotJudgeItsTextForTheFirstCommand()
	{
		// Arrange: the login text ends at a prompt 0.2 s before the wait for it is over, so the quiet period does not pass.
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time);
		_ = transport.EmitAfter(TimeSpan.FromSeconds(1.8), "Alpha OS\r\n" + PROMPT);
		transport.Responder = static write => write == "\n" ? [] : [new ScriptChunk("nothing\r\n" + PROMPT)];

		// Act
		DeviceTypeDetectionResult result = await DetectAsync(transport, Registry(), new DeviceTypeDetectionOptions { ProbeTimeout = TimeSpan.FromSeconds(2) });

		// Assert
		Assert.Empty(result.Candidates);
	}

	/// <summary>Verifies that login text longer than the reply limit ends the wait for it, and that the run goes on.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Detect_WhenTheLoginTextIsLongerThanTheLimit_GoesOnToTheCommands()
	{
		// Arrange
		ScriptedDeviceTransport transport = Device(new string('x', 2000) + "\r\n" + PROMPT, static command => Reply(command, command == "show beta" ? "Beta OS" : "nothing"));

		// Act
		DeviceTypeDetectionResult result = await DetectAsync(transport, Registry(), new DeviceTypeDetectionOptions { MaxProbeOutputLength = 1024 });

		// Assert
		Assert.Equal([new DeviceTypeMatch("beta_os", 80)], result.Candidates);
	}

	/// <summary>Verifies that text left over before the echo of a command does not use up the length of its reply.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Detect_WhenLeftOverTextFillsTheLimitBeforeTheEcho_StillReadsTheReply()
	{
		// Arrange
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time).Emit(PROMPT);
		transport.Responder = static write => write.TrimEnd('\n') switch
		{
			"" => null,
			"show beta" => [new ScriptChunk(new string('x', 2000) + "\r\n"), new ScriptChunk(Reply("show beta", "Beta OS"), TimeSpan.FromSeconds(1))],
			string command => [new ScriptChunk(Reply(command, "nothing"))],
		};

		// Act
		DeviceTypeDetectionResult result = await DetectAsync(transport, Registry(), new DeviceTypeDetectionOptions { MaxProbeOutputLength = 1024 });

		// Assert
		Assert.Equal([new DeviceTypeMatch("beta_os", 80)], result.Candidates);
	}

	/// <summary>
	/// Verifies that a signature whose pattern ran out of match time is not judged again: a later reply that it would match at once reports nothing. The test takes one match timeout of the real clock (about 5 seconds).
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	[Trait("Category", "Slow")]
	public async Task Detect_WhenAPatternRanOutOfMatchTime_DoesNotJudgeItAgain()
	{
		// Arrange
		DetectionSignature slow = new() { Source = DetectionSource.LoginText, Pattern = "(?=a)(a+)+$|Gamma OS", Priority = 80 };
		ScriptedDeviceTransport transport = Device(new string('a', 40) + "!\r\n" + PROMPT, static command => Reply(command, "Gamma OS"));

		// Act
		DeviceTypeDetectionResult result = await DetectAsync(transport, Registry(slow));

		// Assert
		Assert.Empty(result.Candidates);
	}
}
