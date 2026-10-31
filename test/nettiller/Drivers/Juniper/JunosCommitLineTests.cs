// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Juniper;

/// <summary>
/// The plan the Junos driver makes of its commit options, and what a commit with them does on the device.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JunosCommitLineTests
{
	[Theory]
	[InlineData(false, false, null, null, false, "commit")]
	[InlineData(false, false, null, "", false, "commit")]
	[InlineData(false, false, null, "change 7", false, "commit comment \"change 7\"")]
	[InlineData(false, true, null, null, false, "commit confirmed")]
	[InlineData(false, true, 5, null, false, "commit confirmed 5")]
	[InlineData(false, true, 5, "why", true, "commit confirmed 5 comment \"why\" and-quit")]
	[InlineData(true, false, null, null, false, "commit check")]
	[InlineData(true, false, null, null, true, "commit check and-quit")]
	[InlineData(false, false, null, null, true, "commit and-quit")]
	public void PlanOf_ComposesTheLine(bool check, bool confirm, int? delay, string? comment, bool andQuit, string expected)
	{
		// Arrange
		JuniperJunosCommitOptions options = new() { Check = check, Confirm = confirm, ConfirmDelay = delay, Comment = comment, AndQuit = andQuit };
		CommitSpec spec = JunosPlatform.Descriptor.Commit;

		// Act
		CommitPlan plan = new JuniperJunosDriver().PlanOf(options);

		// Assert
		Assert.Equal(expected, plan.Line);
		Assert.Equal(check ? CommitVariant.Check : confirm ? CommitVariant.Confirmed : CommitVariant.Plain, plan.Variant);
		Assert.Equal(check ? spec.CheckSuccessPatterns : confirm ? spec.ConfirmedSuccessPatterns : spec.SuccessPatterns, plan.SuccessPatterns);
		Assert.False(plan.EmptyReplyIsSuccess);
		Assert.False(plan.LeavesMode);
		Assert.Empty(plan.Questions);
		Assert.Equal(TimeSpan.FromMinutes(2), plan.Timeout);
	}

	[Theory]
	[InlineData(false, false, 5, null, "must be confirmed")]
	[InlineData(true, false, 5, "why", "must be confirmed")]
	[InlineData(false, true, 0, null, "positive number")]
	[InlineData(true, true, -1, "bad\"", "positive number")]
	[InlineData(true, true, null, null, "cannot be combined")]
	[InlineData(true, false, null, "why", "cannot be combined")]
	[InlineData(false, false, null, "say \"hi\"", "must not contain")]
	[InlineData(false, false, null, "back\\slash", "must not contain")]
	[InlineData(false, false, null, "two\nlines", "must not contain")]
	[InlineData(false, true, null, "tab\there", "must not contain")]
	public void PlanOf_RefusesWhatTheLineCannotCarry(bool check, bool confirm, int? delay, string? comment, string rule)
	{
		// Arrange
		JuniperJunosCommitOptions options = new() { Check = check, Confirm = confirm, ConfirmDelay = delay, Comment = comment };

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => new JuniperJunosDriver().PlanOf(options));

		// Assert
		Assert.Contains(rule, failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false, false, "commit confirmed will be automatically rolled back in 10 minutes\r\ncommit confirmed will be rolled back\r\n")]
	[InlineData(false, true, "commit complete\r\n")]
	[InlineData(true, false, "")]
	[InlineData(true, false, "commit complete\r\n")]
	public async Task Commit_TextOfAnotherFormOrSilence_IsNoSuccess(bool check, bool confirm, string reply)
	{
		// Arrange
		JunosLoginDevice device = new();
		JuniperJunosCommitOptions options = new() { Check = check, Confirm = confirm };
		device.Replies[check ? "commit check" : confirm ? "commit confirmed" : "commit"] = reply;
		await using DeviceSession session = await device.OpenAsync();

		// Act / Assert
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => new JuniperJunosDriver().CommitAsync(session, options, TestSessions.Token));
	}

	[Fact]
	public async Task Commit_AndQuit_SendsNoLeaveCommand()
	{
		// Arrange
		JunosLoginDevice device = new();
		device.Replies["commit and-quit"] = "commit complete\r\nExiting configuration mode\r\n";
		await using DeviceSession session = await device.OpenAsync();

		// Act
		string output = await new JuniperJunosDriver().CommitAsync(session, new JuniperJunosCommitOptions { AndQuit = true }, TestSessions.Token);

		// Assert
		Assert.Contains("commit complete", output, StringComparison.Ordinal);
		Assert.Equal("commit and-quit", device.Lines.Last());
	}

	[Fact]
	public async Task Commit_Refused_WritesNothing()
	{
		// Arrange
		JunosLoginDevice device = new();
		await using DeviceSession session = await device.OpenAsync();
		int before = device.Transport.Writes.Count;

		// Act
		_ = await Assert.ThrowsAsync<ArgumentException>(() => new JuniperJunosDriver().CommitAsync(session, new JuniperJunosCommitOptions { ConfirmDelay = 3 }, TestSessions.Token));

		// Assert
		Assert.Equal(before, device.Transport.Writes.Count);
	}

	[Theory]
	[InlineData(false, null)]
	[InlineData(true, null)]
	[InlineData(true, 7)]
	public async Task Commit_TellsTheWriteGateOfATrialOnly(bool confirm, int? delay)
	{
		// Arrange
		RecordingGate gate = new();
		JunosLoginDevice device = new();
		await using DeviceSession session = await TestSessions.OpenAsync(device.Transport, TestSessions.Options("juniper_junos", device.Time, writeGate: gate));

		// Act: the gate refuses, so nothing but its request matters.
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => new JuniperJunosDriver().CommitAsync(session, new JuniperJunosCommitOptions { Confirm = confirm, ConfirmDelay = delay }, TestSessions.Token));

		// Assert
		CommitDetail? expected = confirm ? new CommitDetail { Confirmed = true, ConfirmDelay = delay is { } minutes ? TimeSpan.FromMinutes(minutes) : null } : null;
		GatedWrite write = Assert.Single(Assert.Single(gate.Requests).Writes);
		Assert.Equal(expected, write.Commit);
	}

	private sealed class RecordingGate : ISessionWriteGate
	{
		public List<WriteGateRequest> Requests { get; } = [];

		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			Requests.Add(request);
			return ValueTask.FromResult(CommandPolicyDecision.Deny());
		}
	}
}
