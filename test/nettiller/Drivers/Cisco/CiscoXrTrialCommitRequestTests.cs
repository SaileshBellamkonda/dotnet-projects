// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.TestDoubles;

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Trial commits of IOS XR through the public commit request: with a comment, and the commit that confirms one.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoXrTrialCommitRequestTests
{
	private const string TIME_LINE = "Mon Dec 14 05:20:47.301 UTC";

	private readonly ManualTimeProvider _time = new();

	private readonly XrScript _device = new("router");

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task CommitAsync_WithACommentAndAConfirmDelay_SendsBothWithTheCommentLast()
	{
		// Arrange
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", _device.Attach(_time), _time);

		// Act: the delay is rounded up to whole seconds
		_ = await session.CommitAsync(new CommitRequest { Comment = "change 7", ConfirmDelay = TimeSpan.FromMilliseconds(60500) }, Ct);

		// Assert
		Assert.Equal(["commit confirmed 61 comment change 7"], _device.Commits);
	}

	[Theory]
	[InlineData("why?", null)]
	[InlineData("why?", 60)]
	[InlineData("line\n", 60)]
	public async Task CommitAsync_WithACommentTheRouterCannotTake_SendsNothing(string comment, int? seconds)
	{
		// Arrange
		ScriptedDeviceTransport transport = _device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		int writes = transport.Writes.Count;
		CommitRequest request = new() { Comment = comment, ConfirmDelay = seconds is { } value ? TimeSpan.FromSeconds(value) : null };

		// Act
		_ = await Assert.ThrowsAsync<ArgumentException>(() => session.CommitAsync(request, Ct));

		// Assert
		Assert.Equal(writes, transport.Writes.Count);
	}

	[Fact]
	public async Task CommitAsync_AfterATrialCommit_ReportsTheConfirmingReplyAsSuccess()
	{
		// Arrange
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", _device.Attach(_time), _time);
		_ = await session.CommitAsync(new CommitRequest { ConfirmDelay = TimeSpan.FromSeconds(60) }, Ct);

		// Act
		string output = await session.CommitAsync(new CommitRequest(), Ct);

		// Assert
		Assert.Contains("% Confirming commit for trial session.", output, StringComparison.Ordinal);
		Assert.Equal(["commit confirmed 60", "commit"], _device.Commits);
	}

	[Theory]
	[InlineData(TIME_LINE + "\n\n% Confirming commit for trial session.", true)]
	[InlineData(TIME_LINE + "\n% Confirming commit for trial session.", true)]
	[InlineData(TIME_LINE + "\n\n% Confirming commit for trial session.\nmore", false)]
	[InlineData("% Confirming commit for trial session.", false)]
	[InlineData(TIME_LINE + "\n\n% Something else happened.", false)]
	public void TrialConfirmedPattern_MatchesOnlyTheTimeLineAndTheNotice(string reply, bool expected)
	{
		// Act
		bool matched = Regex.IsMatch(reply, CiscoXrPlatform.TRIAL_CONFIRMED_PATTERN, RegexOptions.None, TimeSpan.FromSeconds(1));

		// Assert
		Assert.Equal(expected, matched);
	}
}
