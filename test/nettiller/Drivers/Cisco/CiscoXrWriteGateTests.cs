// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of what the write gate is told about a commit that the IOS XR driver builds from its own options (<see cref="CiscoXrCommitOptions"/>): the label, the replace flag and the confirm time, and that a gate which refuses on any one of them stops the commit before
/// anything is written.
/// </summary>
/// <remarks>
/// The options and the driver entry point that takes them are internal to the package, so these tests belong to the test project of the package. They were part of the write-gate tests of the core before the Cisco drivers moved out of it; every expected text and
/// code is a literal written here.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoXrWriteGateTests
{
	private const string DENIED_CODE = "gate.readonly";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private (string DeviceType, ScriptedDeviceTransport Transport, Func<IReadOnlyList<string>> Commits, Func<DeviceSession, Task> Commit) PlanFirstPlatformCommit(CiscoXrCommitOptions options)
	{
		XrScript device = new("router");
		return ("cisco_xr", device.Attach(_time), () => device.Commits, session => new CiscoXrDriver().CommitAsync(session, options, Ct));
	}

	/// <summary>
	/// Verifies that a commit that a driver builds from the options of its platform tells the gate the label, the replace flag and the confirm time (the delay in seconds on this platform, as a time span) with the comment as the
	/// text, and that a commit with none of them shows no detail.
	/// </summary>
	/// <param name="label">The label, or <see langword="null"/>; an empty label is no label.</param>
	/// <param name="replace">Whether the commit replaces.</param>
	/// <param name="comment">The comment, or <see langword="null"/>.</param>
	/// <param name="confirmSeconds">The confirm delay in seconds, or <see langword="null"/> for a commit that is not a trial.</param>
	[Theory]
	[InlineData("nightly", false, null, null)]
	[InlineData(null, true, "c1", null)]
	[InlineData("nightly", true, null, null)]
	[InlineData("nightly", true, null, 60)]
	[InlineData(null, false, null, 60)]
	[InlineData(null, false, "c1", null)]
	[InlineData(null, false, null, null)]
	[InlineData("", false, null, null)]
	[InlineData("", true, null, null)]
	[InlineData("", false, null, 60)]
	public async Task CommitAsync_WithTheOptionsOfTheFirstPlatform_TellsTheGateTheLabelTheReplaceFlagAndTheConfirmTime(string? label, bool replace, string? comment, int? confirmSeconds)
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_xr", _time, writeGate: gate));
		CiscoXrDriver driver = new();
		int writesAfterOpen = transport.Writes.Count;

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => driver.CommitAsync(session, new CiscoXrCommitOptions { Label = label, Replace = replace, Comment = comment, ConfirmDelay = confirmSeconds }, Ct));

		// Assert
		GatedWrite write = Assert.Single(Assert.Single(gate.Requests).Writes);
		Assert.Equal(WriteKind.Commit, write.Kind);
		Assert.Equal(comment ?? string.Empty, write.Text);
		if (string.IsNullOrEmpty(label) && !replace && confirmSeconds is null)
		{
			Assert.Null(write.Commit);
		}
		else
		{
			CommitDetail detail = Assert.IsType<CommitDetail>(write.Commit);
			Assert.Equal(string.IsNullOrEmpty(label) ? null : label, detail.Label);
			Assert.Equal(replace, detail.Replace);
			Assert.Equal(confirmSeconds is not null, detail.Confirmed);
			Assert.Equal(confirmSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : null, detail.ConfirmDelay);
			Assert.Empty(detail.PartialScope);
		}

		Assert.Empty(device.Commits);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that a gate that refuses on any one member of the detail stops the commit before it is written: the label, the replace flag and a confirm time. The
	/// device is sent nothing, no commit is made, the refusal carries the reason code, and the shell state is still known.
	/// </summary>
	/// <param name="member">The member that the gate refuses on.</param>
	[Theory]
	[InlineData("label")]
	[InlineData("replace")]
	[InlineData("confirm-time")]
	public async Task CommitAsync_WhenTheGateRefusesOnAMemberOfTheDetail_WritesNothing(string member)
	{
		// Arrange
		Func<CommitDetail, bool> refuses = member switch
		{
			"label" => static detail => detail.Label is not null,
			"replace" => static detail => detail.Replace,
			_ => static detail => detail.ConfirmDelay is not null,
		};
		RecordingGate gate = new((request, _) => ValueTask.FromResult(request.Writes.Any(write => write.Commit is { } detail && refuses(detail)) ? CommandPolicyDecision.Deny(DENIED_CODE) : CommandPolicyDecision.Allow()));
		(string deviceType, ScriptedDeviceTransport transport, Func<IReadOnlyList<string>> commits, Func<DeviceSession, Task> commit) = member switch
		{
			"label" => PlanFirstPlatformCommit(new CiscoXrCommitOptions { Label = "nightly" }),
			"replace" => PlanFirstPlatformCommit(new CiscoXrCommitOptions { Replace = true }),
			_ => PlanFirstPlatformCommit(new CiscoXrCommitOptions { ConfirmDelay = 60 }),
		};
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options(deviceType, _time, writeGate: gate));
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => commit(session));

		// Assert
		Assert.Contains(DENIED_CODE, refusal.Message, StringComparison.Ordinal);
		Assert.Empty(commits());
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a gate that allows the detail lets the commit run: a commit with a label and the replace flag reaches the device after the gate was asked once.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheGateAllowsTheDetail_RunsTheCommit()
	{
		// Arrange
		RecordingGate gate = new();
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_xr", _time, writeGate: gate));
		CiscoXrDriver driver = new();

		// Act
		_ = await driver.CommitAsync(session, new CiscoXrCommitOptions { Label = "nightly", Replace = true }, Ct);

		// Assert
		Assert.Equal(["commit replace label nightly"], device.Commits);
		CommitDetail detail = Assert.IsType<CommitDetail>(Assert.Single(Assert.Single(gate.Requests).Writes).Commit);
		Assert.Equal("nightly", detail.Label);
		Assert.True(detail.Replace);
	}

	/// <summary>A gate that records every request and answers with the function it was given; without one it allows everything.</summary>
	/// <param name="decide">Decides each request, or <see langword="null"/> to allow it.</param>
	private sealed class RecordingGate(Func<WriteGateRequest, CancellationToken, ValueTask<CommandPolicyDecision>>? decide = null) : ISessionWriteGate
	{
		private readonly List<WriteGateRequest> _requests = [];

		/// <summary>Gets the requests the gate got, in order.</summary>
		public List<WriteGateRequest> Requests => _requests;

		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			_requests.Add(request);
			return decide is null ? ValueTask.FromResult(CommandPolicyDecision.Allow()) : decide(request, cancellationToken);
		}

		/// <summary>Creates a gate that denies every request with the given code.</summary>
		/// <param name="code">The reason code.</param>
		/// <returns>The gate.</returns>
		public static RecordingGate Denying(string code = DENIED_CODE) => new((_, _) => ValueTask.FromResult(CommandPolicyDecision.Deny(code)));
	}
}
