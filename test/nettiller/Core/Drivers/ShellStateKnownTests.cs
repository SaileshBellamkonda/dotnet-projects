// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;
using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="DriverContext.ShellStateKnown"/>: whether the engine still vouches for the state of the shell, as a driver hook sees it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ShellStateKnownTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<DeviceSession> OpenAsync(SeamDriver driver, CandidateDevice device) =>
		await TestSessions.OpenAsync(
			device.Transport,
			TestSessions.Options(driver.Platform.Name, _time, driverRegistry: DeviceDriverRegistry.CreateBuilder().Add(driver.Platform.Name, () => driver).Build()));

	/// <summary>
	/// Verifies that a hook sees the shell as known while the session is healthy and as not known once the session was told about a failure it cannot vouch for.
	/// </summary>
	[Fact]
	public async Task EnterConfigAsync_AfterTheSessionWasToldOfAFailure_SeesTheShellAsNotKnown()
	{
		// Arrange
		SeamDriver driver = new(CandidateDescriptors.Base());
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(driver, device);
		_ = await session.SendConfigAsync(["set a"], null, Ct);
		session.NoteOperationFailure(new InvalidOperationException("The caller gave up on an operation."));

		// Act
		_ = await session.SendConfigAsync(["set b"], null, Ct);

		// Assert
		Assert.Equal([true, false], driver.Entered);
	}

	/// <summary>
	/// Verifies the context of an engine session that has no session around it: it vouches for the shell, as the base class of a context does.
	/// </summary>
	[Fact]
	public void ShellStateKnown_WithoutASessionStateMachine_IsTrue()
	{
		// Arrange
		DriverContext fake = new FakeDriverContext(CandidateDescriptors.Base());
		CandidateDevice device = new(_time);
		SessionContext bare = new(
			device.Transport,
			TestSessions.Options("generic", _time),
			CandidateDescriptors.Base(),
			new SecretSet(TestSessions.PASSWORD, TestSessions.SECRET),
			new PatternCache());

		// Act
		bool fakeKnows = fake.ShellStateKnown;
		bool bareKnows = bare.ShellStateKnown;

		// Assert
		Assert.True(fakeKnows);
		Assert.True(bareKnows);
	}

	/// <summary>
	/// Verifies that the context follows its state machine: known while the session is healthy, not known once it was poisoned.
	/// </summary>
	[Fact]
	public void ShellStateKnown_WithASessionStateMachine_FollowsThePoisonFlag()
	{
		// Arrange
		SessionStateMachine state = new();
		state.Authenticate();
		state.Prepare();
		state.Ready();
		CandidateDevice device = new(_time);
		SessionContext context = new(
			device.Transport,
			TestSessions.Options("generic", _time),
			CandidateDescriptors.Base(),
			new SecretSet(TestSessions.PASSWORD, TestSessions.SECRET),
			new PatternCache(),
			state);

		// Act
		bool before = context.ShellStateKnown;
		_ = state.Poison();
		bool after = context.ShellStateKnown;

		// Assert
		Assert.True(before);
		Assert.False(after);
	}

	/// <summary>A driver that records whether the shell was known each time a send entered the mode.</summary>
	/// <param name="descriptor">The description of the platform.</param>
	private sealed class SeamDriver(PlatformDescriptor descriptor) : DeviceDriver(descriptor)
	{
		public List<bool> Entered { get; } = [];

		protected internal override ValueTask<string> EnterConfigAsync(DriverContext context, string? command, CancellationToken cancellationToken)
		{
			Entered.Add(context.ShellStateKnown);
			return base.EnterConfigAsync(context, command, cancellationToken);
		}
	}
}
