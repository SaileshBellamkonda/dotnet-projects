// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Nokia;

/// <summary>
/// Tests of two sessions of one SR Linux account: each session stages its lines in a candidate of its own, so neither commits, discards or takes over what the other staged, and finished candidates do not
/// pile up on the router.
/// </summary>
/// <remarks>
/// The device is the SR Linux script with the platform of the product. It keeps the candidates by name, as the router does, and attaching it twice models two sessions that are open at the same time.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class NokiaSrlSessionIsolationTests
{
	private const string FIRST_LINE = "set / interface ethernet-1/1 admin-state disable";

	private const string SECOND_LINE = "set / interface ethernet-1/2 admin-state disable";

	private const string BAD_LINE = "set / bogus-path foo";

	private const string ENTER_NAMED = "enter candidate private name ";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a send with commit of one session, while another session holds staged lines, commits its own lines only and leaves the other session its lines to commit.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhileAnotherSessionHoldsStagedLines_CommitsItsOwnAndKeepsTheOthers()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport first = device.Attach(_time);
		await using DeviceSession firstSession = await TestSessions.OpenAsync("nokia_srl", first, _time);
		_ = await firstSession.SendConfigAsync([FIRST_LINE], new ConfigOptions { ExitConfigMode = false }, Ct);
		ScriptedDeviceTransport second = device.Attach(_time);
		await using DeviceSession secondSession = await TestSessions.OpenAsync("nokia_srl", second, _time);

		// Act
		_ = await secondSession.SendConfigAsync([SECOND_LINE], new ConfigOptions { CommitAfter = true }, Ct);
		string[] afterSecond = [.. device.Running];
		string output = await firstSession.CommitAsync(null, Ct);

		// Assert
		Assert.Equal([SECOND_LINE], afterSecond);
		Assert.Contains("All changes have been committed.", output, StringComparison.Ordinal);
		Assert.Equal([SECOND_LINE, FIRST_LINE], device.Running);
		Assert.DoesNotContain("discard stay\n", first.Writes);
		Assert.DoesNotContain("discard stay\n", second.Writes);
	}

	/// <summary>
	/// Verifies that the cleanup of a rejected send, and the close of its session, discard the lines of that session and not the lines another session staged.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenARejectedSendIsCleanedUp_KeepsTheLinesOfTheOtherSession()
	{
		// Arrange
		NokiaSrlScript device = new();
		device.RejectedConfig.Add(BAD_LINE);
		ScriptedDeviceTransport first = device.Attach(_time);
		await using DeviceSession firstSession = await TestSessions.OpenAsync("nokia_srl", first, _time);
		_ = await firstSession.SendConfigAsync([FIRST_LINE], new ConfigOptions { ExitConfigMode = false }, Ct);
		ScriptedDeviceTransport second = device.Attach(_time);
		DeviceSession secondSession = await TestSessions.OpenAsync("nokia_srl", second, _time);

		// Act
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => secondSession.SendConfigAsync([SECOND_LINE, BAD_LINE], new ConfigOptions { CommitAfter = true }, Ct));
		await secondSession.DisposeAsync();

		// Assert
		Assert.Equal([FIRST_LINE], device.Candidate);
		Assert.Empty(device.Running);
	}

	/// <summary>
	/// Verifies that every session gives its candidate a name of its own, and keeps that name for as long as it lives.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OfTwoSessions_EntersOneNamedCandidatePerSession()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport first = device.Attach(_time);
		await using DeviceSession firstSession = await TestSessions.OpenAsync("nokia_srl", first, _time);
		ScriptedDeviceTransport second = device.Attach(_time);
		await using DeviceSession secondSession = await TestSessions.OpenAsync("nokia_srl", second, _time);
		ConfigOptions commit = new() { CommitAfter = true };

		// Act
		_ = await firstSession.SendConfigAsync([FIRST_LINE], commit, Ct);
		_ = await firstSession.SendConfigAsync([SECOND_LINE], commit, Ct);
		_ = await secondSession.SendConfigAsync([SECOND_LINE], commit, Ct);

		// Assert
		string[] firstEntries = EntriesOf(first);
		string[] secondEntries = EntriesOf(second);
		Assert.Equal(2, firstEntries.Length);
		Assert.Equal(firstEntries[0], firstEntries[1]);
		Assert.Matches(@"\Aenter candidate private name nettiller-[0-9a-f]{12}\n\z", firstEntries[0]);
		Assert.NotEqual(firstEntries[0], Assert.Single(secondEntries));
	}

	/// <summary>
	/// Verifies that no candidate is left on the router after a session, however its lines ended: committed, discarded when the configuration mode was left, discarded at close, or discarded after a
	/// rejected line.
	/// </summary>
	/// <param name="commit">Whether the send asks for a commit.</param>
	/// <param name="exit">Whether the send leaves the configuration mode.</param>
	/// <param name="rejected">Whether the router rejects the second line.</param>
	[Theory]
	[InlineData(true, true, false)]
	[InlineData(false, true, false)]
	[InlineData(false, false, false)]
	[InlineData(true, false, false)]
	[InlineData(true, true, true)]
	public async Task DisposeAsync_AfterASend_LeavesNoCandidateBehind(bool commit, bool exit, bool rejected)
	{
		// Arrange
		NokiaSrlScript device = new();
		device.RejectedConfig.Add(BAD_LINE);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		Exception? failure = await Record.ExceptionAsync(() =>
			session.SendConfigAsync([FIRST_LINE, rejected ? BAD_LINE : SECOND_LINE], new ConfigOptions { CommitAfter = commit, ExitConfigMode = exit }, Ct));
		await session.DisposeAsync();

		// Assert
		Assert.Equal(rejected, failure is DeviceConfigException);
		Assert.Empty(device.CandidateNames);
	}

	/// <summary>
	/// Verifies that a router that holds as many candidates as it keeps has the ones that lost connections of this driver left behind cleared, and no other one: not the candidate of another client, and
	/// not the candidate a connected session is on.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenLostSessionsFilledTheRouter_ClearsTheirCandidatesOnly()
	{
		// Arrange
		NokiaSrlScript device = new() { MaxCandidates = 4 };
		ScriptedDeviceTransport lost = device.Attach(_time);
		await using DeviceSession lostSession = await TestSessions.OpenAsync("nokia_srl", lost, _time);
		_ = await lostSession.SendConfigAsync([FIRST_LINE], new ConfigOptions { ExitConfigMode = false }, Ct);
		string abandoned = Assert.Single(device.CandidateNames);
		device.Disconnect();
		device.LeaveCandidate("nettiller-0123456789ab", FIRST_LINE);
		device.LeaveCandidate("change-4711", FIRST_LINE);
		ScriptedDeviceTransport live = device.Attach(_time);
		await using DeviceSession liveSession = await TestSessions.OpenAsync("nokia_srl", live, _time);
		_ = await liveSession.SendConfigAsync([FIRST_LINE], new ConfigOptions { ExitConfigMode = false }, Ct);
		string held = device.CandidateNames[^1];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync([SECOND_LINE], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.True(result.Committed);
		Assert.Equal([SECOND_LINE], device.Running);
		Assert.Equal(["change-4711", held], device.CandidateNames);
		Assert.Contains($"tools system configuration candidate {abandoned} clear\n", transport.Writes);
		Assert.Contains("tools system configuration candidate nettiller-0123456789ab clear\n", transport.Writes);
		Assert.Equal([FIRST_LINE], device.LinesOf(held));
	}

	/// <summary>
	/// Verifies that a router that is full of candidates this driver may not clear refuses the send before any line is written.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheRouterIsFullOfOtherCandidates_ThrowsBeforeWritingALine()
	{
		// Arrange
		NokiaSrlScript device = new() { MaxCandidates = 2 };
		device.LeaveCandidate("change-4711", FIRST_LINE);
		device.LeaveCandidate("change-4712", FIRST_LINE);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => session.SendConfigAsync([SECOND_LINE], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Config, exception.Kind);
		Assert.DoesNotContain(SECOND_LINE + "\n", transport.Writes);
		Assert.DoesNotContain(transport.Writes, static write => write.StartsWith("tools ", StringComparison.Ordinal));
		Assert.Equal(["change-4711", "change-4712"], device.CandidateNames);
	}

	/// <summary>
	/// Verifies that nothing is cleared on a full router when the list of the configuration sessions cannot be read, because a candidate could then be one a session is on.
	/// </summary>
	/// <param name="reply">What the router prints for the list of sessions.</param>
	[Theory]
	[InlineData("Error: Permission denied")]
	[InlineData("Parsing error: Unknown token 'session'. Options are ['candidate']")]
	public async Task SendConfigAsync_WhenTheSessionListCannotBeRead_ClearsNothing(string reply)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(reply);
		NokiaSrlScript device = new() { MaxCandidates = 1 };
		device.LeaveCandidate("nettiller-0123456789ab", FIRST_LINE);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		const string LIST = "info from state / system configuration session *";
		_ = transport.On(LIST + "\n", $"{LIST}\r\n{reply}\r\n\r\n--{{ running }}--[  ]--\r\nA:admin@n1# ");

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => session.SendConfigAsync([SECOND_LINE], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Config, exception.Kind);
		Assert.Contains(LIST + "\n", transport.Writes);
		Assert.DoesNotContain(transport.Writes, static write => write.StartsWith("tools ", StringComparison.Ordinal));
		Assert.Equal(["nettiller-0123456789ab"], device.CandidateNames);
	}

	/// <summary>
	/// Verifies that a mode command of the caller is sent as it is: the driver names no candidate for it, and a full router is left alone.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithAModeCommandOfTheCaller_EntersWithItAsItIs()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		_ = await session.SendConfigAsync([FIRST_LINE], new ConfigOptions { ConfigModeCommand = ENTER_NAMED + "change-4711", CommitAfter = true }, Ct);

		// Assert
		Assert.Equal([ENTER_NAMED + "change-4711\n"], EntriesOf(transport));
		Assert.Equal([FIRST_LINE], device.Running);
	}

	private static string[] EntriesOf(ScriptedDeviceTransport transport) =>
		[.. transport.Writes.Where(static write => write.StartsWith(ENTER_NAMED, StringComparison.Ordinal))];
}
