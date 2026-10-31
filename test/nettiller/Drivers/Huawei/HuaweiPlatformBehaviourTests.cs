// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

/// <summary>
/// Tests of what the platform description of Huawei VRP and VRPv8 promises beyond the writes of a session: no operation waits for a quiet period, what the device still holds after a rejected line,
/// how many lines a session has written, and the commit judged by a positive marker.
/// </summary>
/// <remarks>
/// The device is the Huawei script with the platform description of the product. Time is virtual: a wait for a quiet period shows as elapsed time, a prompt that ends the reply shows as none. The tests that read the base prompt,
/// or the configuration-mode and save entry points of the session, and the tests of the preflight are in the test project of the core.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class HuaweiPlatformBehaviourTests
{
	private const string LINE_OK = "description uplink";

	private const string LINE_BAD = "bogus-command";

	private const string LINE_NEVER = "never sent";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<(HuaweiScript Device, ScriptedDeviceTransport Transport, DeviceSession Session)> OpenAsync(string deviceType)
	{
		HuaweiScript device = new(vrpv8: deviceType == "huawei_vrpv8");
		device.ShowOutputs["display version"] = ["VRP software"];
		device.RejectedConfig.Add(LINE_BAD);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);
		return (device, transport, session);
	}

	#region Template platforms

	/// <summary>
	/// Verifies that the VRPv8 description keeps its own template platform and falls back to the VRP templates, and that the VRP description it is made from lists no fallback.
	/// </summary>
	[Fact]
	public void Descriptor_OfVrpv8_FallsBackToTheVrpTemplates()
	{
		// Arrange
		PlatformDescriptor vrp = HuaweiPlatform.Descriptor;
		PlatformDescriptor vrpv8 = HuaweiVrpv8Platform.Descriptor;

		// Act & Assert
		Assert.Equal("huawei_vrp", vrp.TemplatePlatform);
		Assert.Empty(vrp.TemplateFallbackPlatforms);
		Assert.Equal("huawei_vrpv8", vrpv8.TemplatePlatform);
		Assert.Equal(["huawei_vrp"], vrpv8.TemplateFallbackPlatforms);
	}

	#endregion

	#region No quiet reads and exact prompts

	/// <summary>
	/// Verifies that opening a session ends at the prompt: the login questions, the first prompt and the setup need no more than one second of the fake clock, the same as the other platforms.
	/// </summary>
	/// <param name="deviceType">The Huawei device type.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("huawei_vrpv8")]
	public async Task OpenAsync_OnHuawei_EndsAtThePromptWithoutQuietPeriods(string deviceType)
	{
		// Arrange
		TimeSpan before = _time.Elapsed;

		// Act
		(_, _, DeviceSession session) = await OpenAsync(deviceType);
		await using DeviceSession opened = session;
		TimeSpan elapsed = _time.Elapsed - before;

		// Assert
		Assert.True(elapsed <= TimeSpan.FromSeconds(1), $"Opening took {elapsed}.");
	}

	/// <summary>
	/// Verifies that a command is answered the moment its prompt arrives: no wait for a quiet period follows the output.
	/// </summary>
	/// <param name="deviceType">The Huawei device type.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("huawei_vrpv8")]
	public async Task SendCommandAsync_OnHuawei_NeedsNoQuietPeriod(string deviceType)
	{
		// Arrange
		(_, _, DeviceSession session) = await OpenAsync(deviceType);
		await using DeviceSession opened = session;
		TimeSpan before = _time.Elapsed;

		// Act
		_ = await session.SendCommandAsync("display version", null, Ct);

		// Assert
		Assert.Equal(TimeSpan.Zero, _time.Elapsed - before);
	}

	/// <summary>
	/// Verifies that a configuration set (system view, lines, the commit of VRPv8, the way out) needs no quiet period.
	/// </summary>
	/// <param name="deviceType">The Huawei device type.</param>
	/// <param name="commit">Whether the send commits (VRPv8 refuses lines that nothing commits).</param>
	[Theory]
	[InlineData("huawei", false)]
	[InlineData("huawei_vrpv8", true)]
	public async Task SendConfigAsync_OnHuawei_NeedsNoQuietPeriod(string deviceType, bool commit)
	{
		// Arrange
		(_, _, DeviceSession session) = await OpenAsync(deviceType);
		await using DeviceSession opened = session;
		TimeSpan before = _time.Elapsed;

		// Act
		_ = await session.SendConfigAsync([LINE_OK, LINE_OK], new ConfigOptions { CommitAfter = commit }, Ct);

		// Assert
		Assert.Equal(TimeSpan.Zero, _time.Elapsed - before);
	}

	#endregion

	#region Rejected lines

	/// <summary>
	/// Verifies on VRP that the lines take effect as they are typed, so the lines before the rejected one are still on the device and the count says so; the line after it is never written.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnVrpWhenALineIsRejected_RetainsTheLinesBeforeIt()
	{
		// Arrange
		(HuaweiScript device, ScriptedDeviceTransport transport, DeviceSession session) = await OpenAsync("huawei");
		await using DeviceSession opened = session;

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync([LINE_OK, LINE_BAD, LINE_NEVER], null, Ct));

		// Assert
		Assert.Equal(1, failure.LineIndex);
		Assert.Equal(1, failure.RetainedLineCount);
		Assert.Equal([LINE_OK], device.AppliedConfig);
		Assert.DoesNotContain(LINE_NEVER + "\n", transport.Writes);
	}

	/// <summary>
	/// Verifies on VRPv8, with a commit requested, that the candidate belongs to the session and the engine leaves the system view after the rejection, so the device holds none of the lines of the send.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnVrpv8WhenALineIsRejectedWithCommit_RetainsNoLine()
	{
		// Arrange
		(HuaweiScript device, ScriptedDeviceTransport transport, DeviceSession session) = await OpenAsync("huawei_vrpv8");
		await using DeviceSession opened = session;

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync([LINE_OK, LINE_BAD, LINE_NEVER], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal(1, failure.LineIndex);
		Assert.Equal(0, failure.RetainedLineCount);
		Assert.Empty(device.Commits);
		Assert.DoesNotContain(LINE_NEVER + "\n", transport.Writes);
	}

	/// <summary>
	/// Verifies on VRPv8, when the session stays in the system view, that the lines before the rejected one are still in the candidate, so the count is their number.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnVrpv8WhenALineIsRejectedAndTheViewIsNotLeft_RetainsTheLinesBeforeIt()
	{
		// Arrange
		(HuaweiScript device, _, DeviceSession session) = await OpenAsync("huawei_vrpv8");
		await using DeviceSession opened = session;

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync([LINE_OK, LINE_BAD], new ConfigOptions { ExitConfigMode = false }, Ct));

		// Assert
		Assert.Equal(1, failure.LineIndex);
		Assert.Equal(1, failure.RetainedLineCount);
		Assert.Equal([LINE_OK], device.Candidate);
		Assert.True(device.InSystemView);
	}

	#endregion

	#region Lines written

	/// <summary>
	/// Verifies that the lines of a send are counted as they are written, the count includes the line the device rejected, and it does not include a line that was never written.
	/// </summary>
	/// <param name="deviceType">The Huawei device type.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("huawei_vrpv8")]
	public async Task SendConfigAsync_OnHuawei_CountsTheLinesItWrote(string deviceType)
	{
		// Arrange
		(_, _, DeviceSession session) = await OpenAsync(deviceType);
		await using DeviceSession opened = session;
		ConfigOptions options = new() { CommitAfter = deviceType == "huawei_vrpv8" };
		_ = await session.SendConfigAsync([LINE_OK, LINE_OK], options, Ct);
		int afterTwoLines = session.ConfigLinesSent;

		// Act
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync([LINE_OK, LINE_BAD, LINE_NEVER], options, Ct));

		// Assert
		Assert.Equal(2, afterTwoLines);
		Assert.Equal(2, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies that a session that cannot enter the system view has written no line, and the count of the earlier send does not stay behind.
	/// </summary>
	/// <param name="deviceType">The Huawei device type.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("huawei_vrpv8")]
	public async Task SendConfigAsync_OnHuaweiWhenTheSystemViewCannotBeEntered_CountsNoLine(string deviceType)
	{
		// Arrange
		(_, ScriptedDeviceTransport transport, DeviceSession session) = await OpenAsync(deviceType);
		await using DeviceSession opened = session;
		ConfigOptions options = new() { CommitAfter = deviceType == "huawei_vrpv8" };
		_ = await session.SendConfigAsync([LINE_OK, LINE_OK], options, Ct);
		Assert.Equal(2, session.ConfigLinesSent);
		transport.On("system-view\n", "system-view\r\n");

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendConfigAsync([LINE_OK], options, Ct));

		// Assert
		Assert.Equal(0, session.ConfigLinesSent);
	}

	#endregion

	#region Fixed messages

	/// <summary>
	/// Verifies on VRP that the message of a rejected line is fixed text that holds neither the line nor a word of what the device printed; the device text is in the data of the exception.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnVrpWhenALineIsRejected_TheMessageHoldsNeitherTheLineNorTheDeviceText()
	{
		// Arrange
		(_, _, DeviceSession session) = await OpenAsync("huawei");
		await using DeviceSession opened = session;

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync([LINE_BAD], null, Ct));

		// Assert
		Assert.DoesNotContain(LINE_BAD, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("Unrecognized", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("Error:", failure.Message, StringComparison.Ordinal);
		Assert.Contains("Unrecognized command", failure.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies on VRPv8 that the message of a refused commit holds no word of what the device printed, neither the matched error nor the text around it.
	/// </summary>
	[Fact]
	public async Task CommitAsync_OnVrpv8WhenTheDeviceRefusesTheCommit_TheMessageHoldsNoDeviceText()
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true) { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.False(string.IsNullOrEmpty(failure.MatchedError));
		Assert.DoesNotContain(failure.MatchedError, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("Error:", failure.Message, StringComparison.Ordinal);
		Assert.Contains(failure.MatchedError, failure.Output, StringComparison.Ordinal);
	}

	#endregion

	#region The description

	/// <summary>
	/// Verifies that both descriptions are valid as they stand: a description the validator refuses would stop the registry from building.
	/// </summary>
	[Fact]
	public void Descriptors_OfBothGenerations_FindNoProblem()
	{
		// Act
		IReadOnlyList<PlatformViolation> vrp = HuaweiPlatform.Descriptor.Validate();
		IReadOnlyList<PlatformViolation> vrpv8 = HuaweiVrpv8Platform.Descriptor.Validate();

		// Assert
		Assert.Empty(vrp);
		Assert.Empty(vrpv8);
	}

	/// <summary>
	/// Verifies that the validator requires a positive marker of success of a candidate commit, so the VRPv8 description cannot lose its marker unnoticed.
	/// </summary>
	[Fact]
	public void Validate_OnVrpv8WithoutASuccessMarker_ReportsTheCommit()
	{
		// Arrange
		PlatformDescriptor without = HuaweiVrpv8Platform.Descriptor with { Commit = HuaweiVrpv8Platform.Descriptor.Commit with { SuccessPatterns = [] } };

		// Act
		IReadOnlyList<PlatformViolation> violations = without.Validate();

		// Assert
		Assert.Contains(violations, static violation => violation.Path.StartsWith("Commit", StringComparison.Ordinal));
	}

	#endregion
}
