// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of what the session pool asks of a <see cref="DeviceSession"/>: whether it can serve another call, and whether it still answers.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionPoolingTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport)> OpenAsync(bool privileged = true)
	{
		CiscoIosScript device = new("router", startPrivileged: privileged);
		ScriptedDeviceTransport transport = device.Attach(_time);
		return (await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_ios", _time)), transport);
	}

	/// <summary>
	/// Verifies that a ready session at the prompt of the user mode or of the privileged mode can be reused.
	/// </summary>
	/// <param name="privileged">Whether the login lands in the privileged mode.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task IsReusable_ForAReadySessionAtABasePrompt_IsTrue(bool privileged)
	{
		// Arrange
		(DeviceSession session, _) = await OpenAsync(privileged);
		await using DeviceSession scope = session;

		// Act
		bool reusable = session.IsReusable;

		// Assert
		Assert.True(reusable);
	}

	/// <summary>
	/// Verifies that a session in a configuration mode cannot be reused.
	/// </summary>
	[Fact]
	public async Task IsReusable_InConfigurationMode_IsFalse()
	{
		// Arrange
		(DeviceSession session, _) = await OpenAsync();
		await using DeviceSession scope = session;
		_ = await session.EnterConfigModeAsync(cancellationToken: Ct);

		// Act
		bool reusable = session.IsReusable;

		// Assert
		Assert.False(reusable);
	}

	/// <summary>
	/// Verifies that a session whose shell state is not known cannot be reused.
	/// </summary>
	[Fact]
	public async Task IsReusable_WhenTheShellStateIsNotKnown_IsFalse()
	{
		// Arrange
		(DeviceSession session, _) = await OpenAsync();
		await using DeviceSession scope = session;
		session.NoteOperationFailure(new TimeoutException());

		// Act
		bool reusable = session.IsReusable;

		// Assert
		Assert.False(reusable);
	}

	/// <summary>
	/// Verifies that a closed session and a session whose channel the device closed cannot be reused.
	/// </summary>
	[Fact]
	public async Task IsReusable_AfterTheCloseOrTheLossOfTheChannel_IsFalse()
	{
		// Arrange
		(DeviceSession closed, _) = await OpenAsync();
		(DeviceSession lost, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = lost;
		await closed.DisposeAsync();
		transport.Close();

		// Act
		bool[] reusable = [closed.IsReusable, lost.IsReusable];

		// Assert
		Assert.All(reusable, Assert.False);
	}

	/// <summary>
	/// Verifies that a session whose operation is running cannot be reused.
	/// </summary>
	[Fact]
	public async Task IsReusable_WhileAnOperationRuns_IsFalse()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.Responder = static write => write.StartsWith("show hang", StringComparison.Ordinal) ? [] : null;
		Task<CommandResult> running = session.SendCommandAsync("show hang", new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(5) }, Ct);

		// Act
		bool reusable = session.IsReusable;
		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => running);

		// Assert
		Assert.False(reusable);
	}

	/// <summary>
	/// Verifies that a session that answers the Enter within the limit passes the check, and that the check wrote the Enter and nothing else.
	/// </summary>
	[Fact]
	public async Task IsResponsiveAsync_WhenThePromptComes_IsTrue()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		int writes = transport.Writes.Count;

		// Act
		bool responsive = await session.IsResponsiveAsync(TimeSpan.FromSeconds(1), Ct);

		// Assert
		Assert.True(responsive);
		Assert.Equal(["\n"], transport.Writes.Skip(writes));
		Assert.True(session.IsReusable);
	}

	/// <summary>
	/// Verifies that a session that does not answer fails the check after the limit, and is then not reusable.
	/// </summary>
	[Fact]
	public async Task IsResponsiveAsync_WhenTheDeviceIsSilent_IsFalseAfterTheLimit()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.Responder = static _ => [];
		TimeSpan before = _time.Elapsed;

		// Act
		bool responsive = await session.IsResponsiveAsync(TimeSpan.FromSeconds(1), Ct);

		// Assert
		Assert.False(responsive);
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));
		Assert.False(session.IsReusable);
	}

	/// <summary>
	/// Verifies that a session that is not reusable fails the check without writing anything.
	/// </summary>
	[Fact]
	public async Task IsResponsiveAsync_ForASessionThatIsNotReusable_WritesNothing()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		_ = await session.EnterConfigModeAsync(cancellationToken: Ct);
		int writes = transport.Writes.Count;

		// Act
		bool responsive = await session.IsResponsiveAsync(TimeSpan.FromSeconds(1), Ct);

		// Assert
		Assert.False(responsive);
		Assert.Equal(writes, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that the cancellation of the caller is thrown and is not taken for a failed check.
	/// </summary>
	[Fact]
	public async Task IsResponsiveAsync_WhenTheCallerCancels_Throws()
	{
		// Arrange
		(DeviceSession session, _) = await OpenAsync();
		await using DeviceSession scope = session;
		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync();

		// Act
		Task<bool> check = session.IsResponsiveAsync(TimeSpan.FromSeconds(1), cancellation.Token);

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => check);
	}
}
