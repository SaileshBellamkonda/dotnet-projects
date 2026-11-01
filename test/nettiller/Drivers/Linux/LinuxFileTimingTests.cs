// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Drivers.Linux;

/// <summary>
/// Tests of the time that the command set of the file transfer waits for the reply of a command, played on a fake clock that the test advances: the digest of a large file may take up to the three hundred seconds that the command set declares, and every other query keeps the
/// default read timeout of the session.
/// </summary>
/// <remarks>
/// The device answers after a delay and the clock is advanced in steps of one second until the call has finished, so the elapsed values are exact to the step: a reply that comes at the limit is waited for, one that comes a second after it is a read timeout that fires at the limit.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LinuxFileTimingTests
{
	private const string PATH = "/var/tmp/backup.tgz";

	private static readonly byte[] _archive = Encoding.ASCII.GetBytes("archive bytes");

	private readonly ManualTimeProvider _time = new();

	private readonly LinuxFileTransferCommandSet _platform = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a digest that the device prints after 299 seconds is waited for, although the read timeout of the session is ten seconds: the command set reads the digest under its own limit of three hundred seconds, and the call finishes when the reply comes.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task GetRemoteHashAsync_WithADigestThatTakes299Seconds_WaitsForIt()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new() { ReplyDelay = static command => command.StartsWith("sha256sum", StringComparison.Ordinal) ? TimeSpan.FromSeconds(299) : TimeSpan.Zero };
		device.Files[PATH] = _archive;
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		TimeSpan start = _time.Elapsed;

		// Act
		Task<string> hash = _platform.GetRemoteHashAsync(session, PATH, Ct);
		await _time.AdvanceUntilCompletedAsync(hash, TimeSpan.FromSeconds(1));
		string digest = await hash;

		// Assert
		TimeSpan waited = _time.Elapsed - start;
		Assert.Equal(Convert.ToHexString(SHA256.HashData(_archive)), digest, ignoreCase: true);
		Assert.Equal(TimeSpan.FromSeconds(299), waited);
	}

	/// <summary>
	/// Verifies that a digest that the device prints after 400 seconds is not waited for: the read times out at the limit of three hundred seconds, with the read timeout exception, and not before it. Together with the digest that takes 299 seconds the limit is pinned to the second: the clock is advanced in steps of one second, and the elapsed values of the three
	/// tests are the exact figures that the stepping produces for the limit of the command set and for the read timeout of the session.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task GetRemoteHashAsync_WithADigestThatTakes400Seconds_TimesOutAtThreeHundredSeconds()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new() { ReplyDelay = static command => command.StartsWith("sha256sum", StringComparison.Ordinal) ? TimeSpan.FromSeconds(400) : TimeSpan.Zero };
		device.Files[PATH] = _archive;
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		TimeSpan start = _time.Elapsed;

		// Act
		Task<string> hash = _platform.GetRemoteHashAsync(session, PATH, Ct);
		await _time.AdvanceUntilCompletedAsync(hash, TimeSpan.FromSeconds(1));
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => hash);

		// Assert
		TimeSpan waited = _time.Elapsed - start;
		Assert.Equal(TimeSpan.FromSeconds(300), waited);
	}

	/// <summary>
	/// Verifies that the other queries keep the default read timeout of the session: a reply that the device prints after sixty seconds times out at the ten seconds of the session, for the existence check, the size and the free space, so only the digest has the long wait.
	/// </summary>
	/// <param name="query">The query: <c>exists</c>, <c>size</c> or <c>space</c>.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("exists")]
	[InlineData("size")]
	[InlineData("space")]
	public async Task Queries_WithAReplyThatTakesSixtySeconds_TimeOutAtTheReadTimeoutOfTheSession(string query)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(query);
		ScriptedLinuxFileDevice device = new() { ReplyDelay = static command => command.Length > 0 && !command.StartsWith("sha256sum", StringComparison.Ordinal) ? TimeSpan.FromSeconds(60) : TimeSpan.Zero };
		device.Files[PATH] = _archive;
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		TimeSpan start = _time.Elapsed;

		// Act
		Task call = query switch
		{
			"exists" => _platform.FileExistsAsync(session, PATH, Ct),
			"size" => _platform.GetFileSizeAsync(session, PATH, Ct),
			"space" => _platform.GetFreeSpaceAsync(session, "/var/tmp", PATH, Ct),
			_ => throw new ArgumentOutOfRangeException(nameof(query), query, "Unknown query."),
		};
		await _time.AdvanceUntilCompletedAsync(call, TimeSpan.FromSeconds(1));
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => call);

		// Assert
		TimeSpan waited = _time.Elapsed - start;
		Assert.Equal(TimeSpan.FromSeconds(10), waited);
	}
}
