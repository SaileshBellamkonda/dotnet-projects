// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the IOS XR description that the driver tests do not cover: the prompts, the commit judged by a positive marker, the questions that are answered only when they have ended, the
/// lines the device still holds after a rejected line, the lines a session has written, and the prompt shapes the mode check must get right.
/// </summary>
/// <remarks>
/// The tests that read the mode check of the session or the commit line that the engine of the core makes are in the test project of the core.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class CiscoXrPlatformBehaviourTests
{
	private const string PROMPT = "RP/0/RP0/CPU0:router";

	private const string TIME_LINE = "Mon Jan  1 00:00:00.000 UTC";

	private const string LINE_OK = "description uplink";

	private const string LINE_BAD = "bogus command";

	private const string LINE_NEVER = "description never sent";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that the platform has no enable step and one mode rule, for the configuration modes: with no enable mode the login mode is the user mode.
	/// </summary>
	[Fact]
	public void Descriptor_HasNoEnableModeAndRecognisesOnlyTheConfigurationPrompt()
	{
		// Arrange
		PlatformDescriptor descriptor = CiscoXrPlatform.Descriptor;

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Empty(violations);
		Assert.Null(descriptor.Enable);
		Assert.Null(descriptor.Save);
		Assert.Equal(PlatformMode.Config, Assert.Single(descriptor.Prompt.Modes).Mode);
		Assert.Null(descriptor.Prompt.BasePromptMaxLength);
	}

	/// <summary>
	/// Verifies that the platform is reached over SSH and over Telnet, and that the login over Telnet is the one of the family: the default prompts, no prompt of its own, no question of its own.
	/// </summary>
	[Fact]
	public void Descriptor_IsReachedOverSshAndTelnetWithTheLoginOfTheFamily()
	{
		// Arrange
		PlatformDescriptor descriptor = CiscoXrPlatform.Descriptor;

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Empty(violations);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog], descriptor.AcceptedLogins);
		Assert.Equivalent(new DialogLoginSpec { NoPasswordPattern = "password required, but none set" }, descriptor.DialogLogin);
	}

	/// <summary>
	/// Verifies which prompts are the configuration mode: every sub-mode and the configuration of the administration plane, but not the exec prompt of that plane, which ends in <c>)#</c> too.
	/// </summary>
	/// <param name="prompt">The prompt.</param>
	/// <param name="expected">Whether the prompt is a configuration prompt.</param>
	[Theory]
	[InlineData("RP/0/RP0/CPU0:router(config)#", true)]
	[InlineData("RP/0/RP0/CPU0:router(config-if)# ", true)]
	[InlineData("RP/0/RP0/CPU0:router(admin-config)#", true)]
	[InlineData("RP/0/RP0/CPU0:router(admin)#", false)]
	[InlineData("RP/0/RP0/CPU0:router#", false)]
	public void ConfigurationRule_RecognisesTheConfigurationPromptsOnly(string prompt, bool expected)
	{
		// Arrange
		string pattern = Assert.Single(CiscoXrPlatform.Descriptor.Prompt.Modes).Pattern;

		// Act
		bool matches = Regex.IsMatch(prompt, pattern);

		// Assert
		Assert.Equal(expected, matches);
	}

	/// <summary>
	/// Verifies on IOS XR that a rejected line with a commit requested leaves the configuration mode, which drops the candidate, so the device holds none of the lines of the send.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenALineIsRejectedWithCommit_RetainsNoLine()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, XrScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		device.RejectedConfig.Add(LINE_BAD);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync([LINE_OK, LINE_BAD, LINE_NEVER], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal(1, failure.LineIndex);
		Assert.Equal(0, failure.RetainedLineCount);
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Commits);
		Assert.DoesNotContain(LINE_NEVER + "\n", transport.Writes);
	}

	/// <summary>
	/// Verifies on IOS XR, when no commit is requested, that the session stays in the configuration mode with the candidate, so the count is the index of the rejected line.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenALineIsRejectedWithoutCommit_RetainsTheLinesBeforeIt()
	{
		// Arrange
		(DeviceSession session, _, XrScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		device.RejectedConfig.Add(LINE_BAD);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync([LINE_OK, LINE_BAD], null, Ct));

		// Assert
		Assert.Equal(1, failure.LineIndex);
		Assert.Equal(1, failure.RetainedLineCount);
		Assert.Equal([LINE_OK], device.Candidate);
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies on IOS XR that the lines of a send are counted as they are written, the count includes the line the device rejected, and it does not include a line that was never written.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_CountsTheLinesItWrote()
	{
		// Arrange
		(DeviceSession session, _, XrScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		device.RejectedConfig.Add(LINE_BAD);

		// Act
		_ = await session.SendConfigAsync([LINE_OK, LINE_OK], new ConfigOptions { CommitAfter = true }, Ct);
		int afterTwoLines = session.ConfigLinesSent;
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync([LINE_OK, LINE_BAD, LINE_NEVER], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal(2, afterTwoLines);
		Assert.Equal(2, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies on IOS XR that a send that cannot enter the configuration mode has written no line, and the count of the earlier send does not stay behind.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheConfigurationModeIsNotEntered_CountsNoLine()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		_ = await session.SendConfigAsync([LINE_OK, LINE_OK], new ConfigOptions { CommitAfter = true }, Ct);
		Assert.Equal(2, session.ConfigLinesSent);
		transport.On("configure terminal\n", "configure terminal\r\n% Configuration locked by another session\r\n" + PROMPT + "#");

		// Act
		_ = await Assert.ThrowsAsync<DeviceModeException>(() => session.SendConfigAsync([LINE_OK], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal(0, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies that text the device prints instead of leaving the configuration mode, after a commit that completed, is carried as data on the confirmed-commit exception and is never in its message: the
	/// step is a read that ran out of time, so its partial output is kept.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheExitReadTimesOutWithText_CarriesTheTextAsDataOnly()
	{
		// Arrange
		const string PARTIAL = "banner-text-without-a-prompt";
		(DeviceSession session, ScriptedDeviceTransport transport, XrScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("end\n", PARTIAL);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
			() => session.SendConfigAsync([LINE_OK], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.True(failure.CommitConfirmed);
		Assert.IsType<DeviceReadTimeoutException>(failure.InnerException);
		Assert.Contains(PARTIAL, failure.PartialOutput, StringComparison.Ordinal);
		Assert.DoesNotContain(PARTIAL, failure.Message, StringComparison.Ordinal);
		Assert.Single(device.Commits);
	}

	/// <summary>
	/// Verifies that only the plan of a replace carries the replace question.
	/// </summary>
	/// <param name="replace">Whether the commit replaces the running configuration.</param>
	/// <param name="questions">How many questions the plan carries.</param>
	[Theory]
	[InlineData(false, 2)]
	[InlineData(true, 3)]
	public void PlanOf_CarriesTheReplaceQuestionOnlyForAReplace(bool replace, int questions)
	{
		// Arrange
		CiscoXrDriver driver = new();

		// Act
		CommitPlan plan = driver.PlanOf(new CiscoXrCommitOptions { Replace = replace });

		// Assert
		Assert.Equal(questions, plan.Questions.Count);
		Assert.Equal(replace, plan.Questions.Contains(CiscoXrPlatform.Replace));
		Assert.Equal(!replace, CiscoXrPlatform.Descriptor.Commit.Questions.Count == plan.Questions.Count);
	}

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport, XrScript Device)> OpenAsync()
	{
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		return (session, transport, device);
	}
}
