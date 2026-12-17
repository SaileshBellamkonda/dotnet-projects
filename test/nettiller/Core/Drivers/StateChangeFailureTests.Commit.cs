// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class StateChangeFailureTests
{
	#region Commit

	/// <summary>
	/// Verifies that a read timeout of a host driver's own commit, which writes its lines without a commit plan, is not retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitAsync_WhenAHostCommitWithoutAPlanTimesOut_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		HostDriver driver = new() { Commit = static (context, token) => ApplyAsync(context, token) };
		await using DeviceSession session = await OpenHostAsync(device, driver);
		Silence(device, "apply");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(cancellationToken: Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadTimeoutException));
	}

	/// <summary>
	/// Verifies that a pattern that runs out of match time in a host driver's own commit without a plan is not retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	[Trait("Category", "Slow")]
	public async Task CommitAsync_WhenAPatternRunsOutOfMatchTimeInAHostCommitWithoutAPlan_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		HostDriver driver = new()
		{
			Commit = static async (context, token) =>
			{
				await context.WriteLineAsync("apply", token);
				DriverReadResult read = await context.ReadUntilAsync(new DriverRead { Patterns = [new ReadPattern { Pattern = "(?=a)(a+)+$", Role = ReadPatternRole.Expect }] }, token);
				return read.Text;
			},
		};
		await using DeviceSession session = await OpenHostAsync(device, driver);
		_ = device.Transport.On("apply\n", "apply\r\n" + new string('a', 40) + "!");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(cancellationToken: Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadException));
	}

	/// <summary>
	/// Verifies that a read timeout of a commit that a driver builds and runs without a plan is not retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitWithAsync_WhenACommitWithoutAPlanTimesOut_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		Silence(device, "apply");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitWithAsync(static (context, token) => ApplyAsync(context, token), comment: null, detail: null, Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadTimeoutException));
	}

	/// <summary>
	/// Verifies that a host driver's commit that runs a plan and then fails while it reads is not retriable: the commit line was written.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitAsync_WhenAHostCommitFailsAfterItsPlan_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		HostDriver driver = new() { ReadsAfterPlan = true };
		await using DeviceSession session = await OpenHostAsync(device, driver);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(cancellationToken: Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadTimeoutException));
		Assert.NotEmpty(device.Commits);
	}

	/// <summary>
	/// Verifies that a failure before the commit line of the engine's own commit, while the configuration mode is entered, stays retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitAsync_WhenEnteringConfigurationModeTimesOutBeforeTheCommitLine_StaysRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		Silence(device, "configure");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(cancellationToken: Token));

		// Assert
		AssertRetriable(failure, typeof(DeviceReadTimeoutException));
	}

	/// <summary>
	/// Verifies that a commit check that times out stays retriable: a check applies nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitAsync_WhenACheckTimesOut_StaysRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		PlatformDescriptor stock = CandidateDescriptors.Base();
		await using DeviceSession session = await OpenAsync(device, stock with { Commit = stock.Commit with { Features = CommitFeatures.Check, CheckCommand = "commit check", CheckSuccessPatterns = ["check ok"] } });
		Silence(device, "commit check");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(new CommitRequest { Check = true }, Token));

		// Assert
		AssertRetriable(failure, typeof(DeviceReadTimeoutException));
	}

	/// <summary>
	/// Verifies that a check of a host driver's own that times out stays retriable: a check applies nothing, whoever runs it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitAsync_WhenAHostCheckWithoutAPlanTimesOut_StaysRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		HostDriver driver = new() { Commit = static (context, token) => ApplyAsync(context, token) };
		await using DeviceSession session = await OpenHostAsync(device, driver);
		Silence(device, "apply");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(new CommitRequest { Check = true }, Token));

		// Assert
		AssertRetriable(failure, typeof(DeviceReadTimeoutException));
	}

	#endregion

	#region Save

	/// <summary>
	/// Verifies that a save that times out is not retriable: the save command is on the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SaveConfigAsync_WhenTheSaveTimesOut_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		Silence(device, "save");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SaveConfigAsync(cancellationToken: Token));

		// Assert
		AssertFinal(failure, typeof(DeviceReadTimeoutException));
	}

	/// <summary>
	/// Verifies that a failure to enter the mode the save runs in, before the save command, stays retriable: nothing that changes the device was sent.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SaveConfigAsync_WhenEnteringConfigurationModeTimesOutBeforeTheSaveCommand_StaysRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		Silence(device, "configure");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SaveConfigAsync(cancellationToken: Token));

		// Assert
		AssertRetriable(failure, typeof(DeviceReadTimeoutException));
		Assert.False(session.HasSentChanges);
		Assert.Empty(device.Saves);
	}

	#endregion
}
