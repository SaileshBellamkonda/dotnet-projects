// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Detection;

/// <summary>
/// Tests of <see cref="SignatureDeviceTypeDetector"/> against a signature whose pattern runs out of match time on the reply of the device: it costs that signature and not the run.
/// </summary>
/// <remarks>
/// <para>
/// A pattern that uses a lookaround cannot run on the linear-time engine, so it is evaluated by the backtracking engine with the match timeout of the session (5 seconds). The pattern of these tests is the textbook
/// nested quantifier behind a lookahead, which never ends on a reply that holds a long run of the letter followed by anything else, so each evaluation of it spends the whole timeout of the real clock.
/// </para>
/// <para>
/// The match timeout is fixed at 5 seconds and the clock of a regular expression is the real one, so the test cannot run on the manual clock of the other tests of the project. It is marked <c>Slow</c> so that a developer can
/// leave it out of a local run (<c>--filter-not-trait Category=Slow</c>); the hermetic step of the project does not filter that category, so it still runs in CI.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SignatureDeviceTypeDetectorPatternTimeoutTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a signature whose pattern runs out of match time on the reply scores nothing, while the other signature of the same command is still judged: the first platform of the command would match the
	/// reply with its second alternative (and with a higher priority) if its pattern ever finished, so it is the timeout that costs it the match, and the second platform is recognized. Detection neither fails nor stops at
	/// the slow pattern, whether the pattern is evaluated while the reply is read or when it is scored. The test takes two match timeouts of the real clock (about 10 seconds).
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	[Trait("Category", "Slow")]
	public async Task Detect_WhenAPatternRunsOutOfMatchTime_CostsThatSignatureOnly()
	{
		// Arrange
		DetectionSignature slow = new() { Command = "show version", Pattern = "(?=a)(a+)+$|Acme OS", Priority = 90 };
		DetectionSignature fast = new() { Command = "show version", Pattern = "Acme OS", Priority = 80 };
		PlatformDescriptor alpha = VendorDescriptors.Linux() with { Name = "alpha_os", Detection = [slow] };
		PlatformDescriptor beta = VendorDescriptors.Linux() with { Name = "beta_os", Detection = [fast] };
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder()
			.Add("alpha_os", () => new DescriptorDriver(alpha))
			.Add("beta_os", () => new DescriptorDriver(beta))
			.Build();

		// The reply does not end like a prompt, so it is judged while it is read, and again when it is scored.
		ScriptedDeviceTransport transport = DetectionDevices.Blank(_time).Emit("host$ ");
		transport.Responder = static write => write.TrimEnd() == "show version"
			? [new ScriptChunk("show version\r\n" + new string('a', 40) + "!\r\nAcme OS 1.0\r\n")]
			: null;
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		SignatureDeviceTypeDetector detector = new(registry, _time);

		// Act
		DeviceTypeDetectionResult result = await detector.DetectAsync(session, null, new DeviceTypeDetectionOptions(), Ct);

		// Assert
		Assert.Equal([new DeviceTypeMatch("beta_os", 80)], result.Candidates);
		Assert.Equal("beta_os", result.BestMatch);
		Assert.Equal(80, result.BestAccuracy);
	}
}
