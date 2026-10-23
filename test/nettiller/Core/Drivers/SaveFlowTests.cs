// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the save flow that every descriptor shares: the mode the save runs in, the question it may ask, and a verdict drawn from the reply of the save alone.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SaveFlowTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static string[] Written(CandidateDevice device, int after) => [.. device.Transport.Writes.Skip(after).Where(static write => write != "\n")];

	/// <summary>
	/// Verifies that a save enters the mode it runs in, writes the command there, and that an empty reply is a success on a platform that says so.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_RunningInConfigMode_EntersTheModeThenSaves()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		string output = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(["configure\n", "save\n"], Written(device, before));
		Assert.Equal(["save"], device.Saves);
		Assert.Contains("save", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the command of the caller replaces the command of the descriptor.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WithACommand_SendsThatCommand()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);

		// Act
		_ = await session.SaveConfigAsync("save startup", cancellationToken: Ct);

		// Assert
		Assert.Contains("save startup\n", device.Transport.Writes);
		Assert.DoesNotContain("save\n", device.Transport.Writes);
	}

	/// <summary>
	/// Verifies that a platform without a save part refuses a save as unsupported before anything is written.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_OnAPlatformWithoutSave_ThrowsUnsupportedWithoutWriting()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base() with { Save = null }, device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SaveConfigAsync(cancellationToken: Ct));

		// Assert
		Assert.Equal(before, device.Transport.Writes.Count);
		Assert.True(session.IsShellStateKnown);
		Assert.Contains("does not support saving", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a reply that matches an error pattern of the save is a failure that carries the matched text and the output and names neither in its message.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WhenTheReplyMatchesASaveErrorPattern_ThrowsWithTheMatchedError()
	{
		// Arrange
		CandidateDevice device = new(_time) { SaveReply = "failed to write /config/boot.cfg" };
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with
		{
			ErrorPatterns = [.. CandidateDescriptors.Base().ErrorPatterns, new ErrorPattern { Pattern = "failed to write", Scope = ErrorScope.Save, Origin = PatternOrigin.Capture, Source = "the scripted test device" }],
		};
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SaveConfigAsync(cancellationToken: Ct));

		// Assert
		Assert.Equal("failed to write", failure.MatchedError);
		Assert.Equal("save", failure.Command);
		Assert.Contains("/config/boot.cfg", failure.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("/config/boot.cfg", failure.Message, StringComparison.Ordinal);
		Assert.Contains("reported errors", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a platform that declares an empty reply as its success refuses any other reply, so an unexpected reply is never a silent pass.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WhenTheReplyIsNotTheExpectedOne_ThrowsThatTheDeviceDidNotReportSuccess()
	{
		// Arrange
		CandidateDevice device = new(_time) { SaveReply = "something unexpected" };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SaveConfigAsync(cancellationToken: Ct));

		// Assert
		Assert.Null(failure.MatchedError);
		Assert.Contains("did not report success", failure.Message, StringComparison.Ordinal);
		Assert.Contains("something unexpected", failure.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("something unexpected", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a success marker of the save is found in the reply, and that a platform that declares a marker and no empty reply refuses an empty one.
	/// </summary>
	/// <param name="reply">The reply of the device.</param>
	/// <param name="succeeds">Whether the save is a success.</param>
	[Theory]
	[InlineData("Saved the configuration", true)]
	[InlineData("", false)]
	[InlineData("Saving did not start", false)]
	public async Task SaveConfigAsync_WithASuccessMarker_IsASuccessOnlyWhenTheReplyHoldsIt(string reply, bool succeeds)
	{
		// Arrange
		CandidateDevice device = new(_time) { SaveReply = reply };
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with { Save = new SaveSpec { Command = "save", RunsIn = PlatformMode.Config, SuccessPatterns = ["Saved the configuration"] } };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SaveConfigAsync(cancellationToken: Ct));

		// Assert
		Assert.Equal(succeeds, failure is null);
		if (!succeeds)
		{
			Assert.IsType<DeviceConfigException>(failure);
		}
	}

	/// <summary>
	/// Verifies that a platform that declares neither a marker nor an empty reply is judged by its error patterns alone.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WithoutAnyMarker_IsAcceptedWhenNoErrorPatternMatches()
	{
		// Arrange
		CandidateDevice device = new(_time) { SaveReply = "whatever the device says" };
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with { Save = new SaveSpec { Command = "save", RunsIn = PlatformMode.Config } };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);

		// Act
		string output = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Contains("whatever the device says", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a refused save leaves the session usable and in the state a save that worked would have left it.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WhenRefused_LeavesTheSessionUsableAndLeavesTheModeBeforeThrowing()
	{
		// Arrange
		CandidateDevice device = new(_time) { SaveReply = "refused" };
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with { Save = CandidateDescriptors.Base().Save! with { LeavesMode = true } };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);

		// Act
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SaveConfigAsync(cancellationToken: Ct));

		// Assert
		Assert.False(device.InConfig);
		Assert.True(session.IsShellStateKnown);
		Assert.False(await session.IsInConfigModeAsync(Ct));
	}

	/// <summary>
	/// Verifies that what leaving the mode prints after the save is not judged: a warning there is no evidence that the save failed.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WhenLeavingTheModePrintsAWarning_JudgesTheSaveFromItsOwnReply()
	{
		// Arrange
		CandidateDevice device = new(_time) { LeaveWarning = "Warning: configuration changes have not been saved." };
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with { Save = CandidateDescriptors.Base().Save! with { LeavesMode = true } };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);

		// Act
		string output = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Contains("Warning: configuration changes have not been saved.", output, StringComparison.Ordinal);
		Assert.Equal(["save"], device.Saves);
	}

	/// <summary>
	/// Verifies that a platform that asks for a probe sends an Enter key and reads the prompt before the save command.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WithAProbeFirst_WritesAnEnterBeforeTheCommand()
	{
		// Arrange
		CandidateDevice device = new(_time);
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with { Save = CandidateDescriptors.Base().Save! with { ProbePromptFirst = true } };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		_ = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(["\n", "configure\n", "\n", "\n", "save\n"], [.. device.Transport.Writes.Skip(before)]);
	}

	/// <summary>
	/// Verifies that the question of a confirmation is answered once with the response of the descriptor, and that the reply after the answer is the one judged.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WhenTheDeviceAsksToConfirm_AnswersWithTheResponse()
	{
		// Arrange
		CandidateDevice device = new(_time) { SaveQuestion = "Overwrite the stored configuration? [y/n]" };
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with
		{
			Save = new SaveSpec { Command = "save", RunsIn = PlatformMode.Config, Confirm = true, ConfirmPattern = @"\[y/n\]", ConfirmResponse = "y", EmptyReplyIsSuccess = true },
		};
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		_ = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(["configure\n", "save\n", "y\n"], Written(device, before));
		Assert.Equal(["y"], device.Answers);
		Assert.Equal(["save"], device.Saves);
	}

	/// <summary>Gets the rows of the empty-response theory: whether the device asks, and the writes expected after the save command.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<bool, string[]> EmptyResponseCases() => new()
	{
		{ true, ["\n"] },
		{ false, [] },
	};

	/// <summary>
	/// Verifies that a confirmation the device does not ask for is not answered, and that an empty response types the Enter key.
	/// </summary>
	/// <param name="asks">Whether the device asks.</param>
	/// <param name="expected">The writes after the save command.</param>
	[Theory]
	[MemberData(nameof(EmptyResponseCases))]
	public async Task SaveConfigAsync_WithAnEmptyResponse_TypesEnterOnlyWhenAsked(bool asks, string[] expected)
	{
		// Arrange
		CandidateDevice device = new(_time) { SaveQuestion = asks ? "Continue? " : null };
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with
		{
			Save = new SaveSpec { Command = "save", RunsIn = PlatformMode.Config, Confirm = true, ConfirmPattern = "Continue\\?", EmptyReplyIsSuccess = true },
		};
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		_ = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		string[] afterSave = [.. device.Transport.Writes.Skip(before).SkipWhile(static write => write != "save\n").Skip(1)];
		Assert.Equal(expected, afterSave);
	}

	/// <summary>
	/// Verifies that a device that floods the channel after the save command fails with the output limit of the session, not with a verdict.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WhenTheDeviceFloods_ThrowsTheOutputLimitWithTheSessionLimit()
	{
		// Arrange
		CandidateDevice device = new(_time);
		_ = device.Transport.On("save\n", "save\r\n" + new string('x', 5000));
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = "candidate_test",
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			TimeProvider = _time,
			MaxBufferedOutputLength = 1000,
			DriverRegistry = DescriptorDriver.RegistryOf(CandidateDescriptors.Base()),
		};
		await using DeviceSession session = await TestSessions.OpenAsync(device.Transport, options);

		// Act
		DeviceOutputLimitExceededException failure = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.SaveConfigAsync(cancellationToken: Ct));

		// Assert
		Assert.Equal(1000, failure.Limit);
	}
}
