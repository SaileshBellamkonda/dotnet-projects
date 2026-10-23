// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the hook a driver overrides to clean up after a rejected line (<see cref="DeviceDriver.LeaveConfigAfterFailureAsync"/>): the session calls it where it leaves the configuration mode,
/// and not when the send goes well or is to stay in the mode.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RejectionCleanupHookTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static PlatformDescriptor SharedCandidate() =>
		CandidateDescriptors.Base() with
		{
			Commit = CandidateDescriptors.Base().Commit with
			{
				Lifetime = CandidateLifetime.Shared,
				Reject = RejectModel.KeepsAccepted,
				DiscardOnExit = false,
				DiscardCommand = "discard",
				CandidateDiffCommand = "diff",
			},
		};

	private async Task<DeviceSession> OpenAsync(HookDriver driver, CandidateDevice device) =>
		await TestSessions.OpenAsync(
			device.Transport,
			TestSessions.Options(driver.Platform.Name, _time, driverRegistry: DeviceDriverRegistry.CreateBuilder().Add(driver.Platform.Name, () => driver).Build()));

	/// <summary>
	/// Verifies that a rejected line is followed by the hook, which stands in for the leaving of the configuration mode: the device stays in the mode, because the hook did not leave it.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenALineIsRejected_CleansUpWithTheHook()
	{
		// Arrange
		HookDriver driver = new(CandidateDescriptors.Base());
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(driver, device);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["set a", "bad line"], new ConfigOptions { CommitAfter = true }, Ct));
		session.NoteOperationFailure(failure);

		// Assert
		Assert.Equal(1, driver.Calls);
		Assert.True(device.InConfig);
		Assert.True(session.IsShellStateKnown);
		Assert.Equal(RejectionCleanup.Left, driver.Seen?.Cleanup);
	}

	/// <summary>
	/// Verifies that a hook that fails makes the state of the shell unknown and that the rejection still reaches the caller.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheHookFails_StillThrowsTheRejectionAndTheStateIsUnknown()
	{
		// Arrange
		HookDriver driver = new(CandidateDescriptors.Base()) { Failure = new DeviceModeException("The block could not be left.") };
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(driver, device);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["set a", "bad line"], new ConfigOptions { CommitAfter = true }, Ct));
		session.NoteOperationFailure(failure);

		// Assert
		Assert.Equal(1, driver.Calls);
		Assert.Equal(1, failure.LineIndex);
		Assert.False(session.IsShellStateKnown);
		Assert.Equal(RejectionCleanup.Failed, driver.Seen?.Cleanup);
		Assert.Null(failure.RetainedLineCount);
	}

	/// <summary>
	/// Verifies that the hook is not called when the send goes well: leaving the mode at the end of a clean send is the ordinary leaving of the mode.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenEveryLineIsAccepted_LeavesTheModeAndDoesNotCallTheHook()
	{
		// Arrange
		HookDriver driver = new(CandidateDescriptors.Base());
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(driver, device);

		// Act
		_ = await session.SendConfigAsync(["set a", "set b"], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.Equal(0, driver.Calls);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that the hook is not called when the caller asked the session to stay in the mode: the engine does no cleanup, and tells the driver so.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenALineIsRejectedAndTheModeIsToBeKept_DoesNotCallTheHook()
	{
		// Arrange
		HookDriver driver = new(CandidateDescriptors.Base());
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(driver, device);

		// Act
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["set a", "bad line"], new ConfigOptions { CommitAfter = true, ExitConfigMode = false }, Ct));

		// Assert
		Assert.Equal(0, driver.Calls);
		Assert.True(device.InConfig);
		Assert.Equal(RejectionCleanup.NotAttempted, driver.Seen?.Cleanup);
	}

	/// <summary>
	/// Verifies that a send refused because the candidate already holds changes is also cleaned up with the hook.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheCandidateIsNotClean_CleansUpWithTheHook()
	{
		// Arrange
		HookDriver driver = new(SharedCandidate());
		CandidateDevice device = new(_time);
		device.Candidate.Add("another administrator's line");
		await using DeviceSession session = await OpenAsync(driver, device);
		ConfigOptions options = new() { CommitAfter = true, DiscardCandidateOnError = true, ErrorPattern = "^% Error" };

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["set a"], options, Ct));

		// Assert
		Assert.Equal(1, driver.Calls);
		Assert.Equal(0, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies that the base hook leaves the configuration mode, so a driver that does not override it behaves as the session did before the hook existed.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenALineIsRejectedAndTheDriverDoesNotOverrideTheHook_LeavesTheMode()
	{
		// Arrange
		CandidateDevice device = new(_time);
		DescriptorDriver driver = new(CandidateDescriptors.Base());
		await using DeviceSession session = await TestSessions.OpenAsync(
			device.Transport,
			TestSessions.Options(driver.Platform.Name, _time, driverRegistry: DeviceDriverRegistry.CreateBuilder().Add(driver.Platform.Name, () => driver).Build()));

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["set a", "bad line"], new ConfigOptions { CommitAfter = true }, Ct));
		session.NoteOperationFailure(failure);

		// Assert
		Assert.False(device.InConfig);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>A driver that cleans up after a rejected line in its own way: it counts the calls, may fail, and does not leave the mode.</summary>
	/// <param name="descriptor">The description of the platform.</param>
	private sealed class HookDriver(PlatformDescriptor descriptor) : DeviceDriver(descriptor)
	{
		public int Calls { get; private set; }

		public Exception? Failure { get; init; }

		public RejectedSend? Seen { get; private set; }

		protected internal override ValueTask<string> LeaveConfigAfterFailureAsync(DriverContext context, CancellationToken cancellationToken)
		{
			Calls++;
			return Failure is null ? ValueTask.FromResult(string.Empty) : ValueTask.FromException<string>(Failure);
		}

		protected internal override int? RetainedLineCountAfterRejection(RejectedSend rejected)
		{
			Seen = rejected;
			return base.RetainedLineCountAfterRejection(rejected);
		}
	}
}
