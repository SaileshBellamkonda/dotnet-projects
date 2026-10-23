// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of how <see cref="DeviceSessionRawExtensions.CommandEchoReadAsync"/> finds the echo of a command in the text a device sends: where the command may appear, what is kept for the next read, which near misses do not
/// count, and how long the search lasts.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionCommandEchoReadTests
{
	private static readonly TimeSpan _tenSeconds = TimeSpan.FromSeconds(10);

	private static readonly TimeSpan _tolerance = TimeSpan.FromMilliseconds(500);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport)> OpenAsync()
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, string.Empty);
		transport.On("\n", string.Empty);
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("generic", _time));
		return (session, transport);
	}

	/// <summary>
	/// Verifies that an echo which arrives in pieces is found once the last piece completes it.
	/// </summary>
	[Fact]
	public async Task CommandEchoReadAsync_WithTheEchoInTwoPieces_FindsItWhenItIsComplete()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.Emit("show ver");
		transport.EmitAfter(TimeSpan.FromMilliseconds(300), "sion\r\n");
		TimeSpan before = _time.Elapsed;

		// Act
		string echo = await session.CommandEchoReadAsync("show version", _tenSeconds, Ct);

		// Assert
		Assert.Equal("show version", echo);
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(300) + _tolerance);
	}

	/// <summary>
	/// Verifies that an echo which arrives exactly at the limit is accepted and one that arrives a little later is not.
	/// </summary>
	/// <param name="delayMilliseconds">When the echo arrives.</param>
	/// <param name="accepted">Whether it is accepted.</param>
	[Theory]
	[InlineData(10_000, true)]
	[InlineData(10_010, false)]
	public async Task CommandEchoReadAsync_WithAnEchoAtTheLimit_AcceptsItOnlyInTime(int delayMilliseconds, bool accepted)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.EmitAfter(TimeSpan.FromMilliseconds(delayMilliseconds), "show x");

		// Act
		Task<string> read = session.CommandEchoReadAsync("show x", _tenSeconds, Ct);

		// Assert
		if (accepted)
		{
			Assert.Equal("show x", await read);
		}
		else
		{
			_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => read);
		}
	}

	/// <summary>
	/// Verifies that an empty command is refused with the name of the parameter.
	/// </summary>
	[Fact]
	public async Task CommandEchoReadAsync_WithAnEmptyCommand_ThrowsArgumentException()
	{
		// Arrange
		(DeviceSession session, _) = await OpenAsync();
		await using DeviceSession scope = session;

		// Act
		ArgumentException failure = await Assert.ThrowsAsync<ArgumentException>(() => session.CommandEchoReadAsync(string.Empty, _tenSeconds, Ct));

		// Assert
		Assert.Equal("command", failure.ParamName);
	}

	/// <summary>
	/// Verifies that a timeout of zero is no limit for this search: a device that never echoes is waited for until the clock of the test double runs out.
	/// </summary>
	[Fact]
	public async Task CommandEchoReadAsync_WithATimeoutOfZero_NeverTimesOut()
	{
		// Arrange
		(DeviceSession session, _) = await OpenAsync();
		await using DeviceSession scope = session;
		TimeSpan before = _time.Elapsed;

		// Act
		_ = await Assert.ThrowsAnyAsync<Exception>(() => session.CommandEchoReadAsync("show x", TimeSpan.Zero, Ct));

		// Assert
		Assert.True(_time.Elapsed - before > TimeSpan.FromHours(5));
	}
}
