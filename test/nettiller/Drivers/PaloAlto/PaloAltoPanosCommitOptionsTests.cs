// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.PaloAlto;

/// <summary>
/// Tests of the options of a PAN-OS commit (<see cref="PaloAltoPanosCommitOptions"/>): the commit line they build, the options that are refused before anything is written, the plan the driver builds from them, the wait
/// they carry, and what the write gate is told about a partial commit.
/// </summary>
/// <remarks>
/// The options and the driver that takes them are internal to the package, so these tests belong to the test project of the package. Every expected text, wait and marker is written out here as a literal, and none is read from the
/// package, so a change of one of them is a deliberate change of a test.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PaloAltoPanosCommitOptionsTests
{
	private const string DENIED_CODE = "gate.readonly";

	private const string SUCCESS_PATTERN = "(?i:Configuration committed successfully)";

	private static readonly TimeSpan _wait = TimeSpan.FromSeconds(45);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Commit line

	/// <summary>
	/// Verifies the commit line for every combination of options, including the partial arguments and the trailing <c>excluded</c>.
	/// </summary>
	/// <param name="comment">The comment, or <see langword="null"/>.</param>
	/// <param name="force">Whether the commit is forced.</param>
	/// <param name="partial">Whether the commit is partial.</param>
	/// <param name="deviceAndNetwork">Whether the device and network scope is named.</param>
	/// <param name="policyAndObjects">Whether the policy and objects scope is named.</param>
	/// <param name="vsys">The virtual system, or <see langword="null"/>.</param>
	/// <param name="noVsys">Whether the option for no virtual system is named.</param>
	/// <param name="expected">The commit line the device gets.</param>
	[Theory]
	[InlineData(null, false, false, false, false, null, false, "commit")]
	[InlineData("c1", false, false, false, false, null, false, "commit description \"c1\"")]
	[InlineData(null, true, false, false, false, null, false, "commit force")]
	[InlineData("c1", true, false, false, false, null, false, "commit description \"c1\" force")]
	public async Task CommitAsync_WithOptions_BuildsTheCommitLine(string? comment, bool force, bool partial, bool deviceAndNetwork, bool policyAndObjects, string? vsys, bool noVsys, string expected)
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		PaloAltoPanosDriver driver = new();
		PaloAltoPanosCommitOptions options = new()
		{
			Comment = comment,
			Force = force,
			Partial = partial,
			ExcludeDeviceAndNetwork = deviceAndNetwork,
			ExcludePolicyAndObjects = policyAndObjects,
			Vsys = vsys,
			NoVsys = noVsys,
		};

		// Act
		await driver.CommitAsync(session, options, Ct);

		// Assert
		Assert.Equal([expected], device.Commits);
	}

	/// <summary>
	/// Verifies that partial-commit arguments without <c>Partial</c>, a forbidden character in the description, and an invalid virtual system name are rejected before anything is sent.
	/// </summary>
	/// <param name="comment">The comment, or <see langword="null"/>.</param>
	/// <param name="partial">Whether the commit is partial.</param>
	/// <param name="deviceAndNetwork">Whether the device and network scope is named.</param>
	/// <param name="policyAndObjects">Whether the policy and objects scope is named.</param>
	/// <param name="vsys">The virtual system, or <see langword="null"/>.</param>
	/// <param name="noVsys">Whether the option for no virtual system is named.</param>
	[Theory]
	[InlineData(null, false, true, false, null, false)]
	[InlineData(null, false, false, true, null, false)]
	[InlineData(null, false, false, false, "vsys1", false)]
	[InlineData(null, false, false, false, null, true)]
	[InlineData("say \"hi\"", false, false, false, null, false)]
	[InlineData("trailing backslash\\", false, false, false, null, false)]
	[InlineData("line one\nline two", false, false, false, null, false)]
	[InlineData(null, true, false, false, "vsys1 force", false)]
	[InlineData(null, true, false, false, "vsys 1", false)]
	[InlineData(null, true, false, false, "vsys1;", false)]
	[InlineData(null, true, false, false, "vsys1\n", false)]
	public async Task CommitAsync_WithInvalidOptions_ThrowsArgumentExceptionWithoutWriting(string? comment, bool partial, bool deviceAndNetwork, bool policyAndObjects, string? vsys, bool noVsys)
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		PaloAltoPanosDriver driver = new();
		PaloAltoPanosCommitOptions options = new()
		{
			Comment = comment,
			Partial = partial,
			ExcludeDeviceAndNetwork = deviceAndNetwork,
			ExcludePolicyAndObjects = policyAndObjects,
			Vsys = vsys,
			NoVsys = noVsys,
		};
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => driver.CommitAsync(session, options, Ct));

		// Assert
		Assert.Equal("options", exception.ParamName);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies the text of each refusal and the order in which the refusals are decided when several faults come together: the options that exist only for a partial commit are judged first, the name of the virtual system
	/// second and the comment last, so a commit with all three faults is refused with the text of the first one.
	/// </summary>
	/// <param name="comment">The comment, or <see langword="null"/>.</param>
	/// <param name="partial">Whether the commit is partial.</param>
	/// <param name="deviceAndNetwork">Whether the device and network scope is named.</param>
	/// <param name="vsys">The virtual system, or <see langword="null"/>.</param>
	/// <param name="expectedStart">The start of the text of the refusal.</param>
	[Theory]
	[InlineData("say \"hi\"", false, false, "bad name", "The commit sets options that exist only for a partial commit. Set the partial flag, or clear those options.")]
	[InlineData(null, false, false, "bad name", "The commit sets options that exist only for a partial commit. Set the partial flag, or clear those options.")]
	[InlineData(null, false, true, null, "The commit sets options that exist only for a partial commit. Set the partial flag, or clear those options.")]
	[InlineData("say \"hi\"", true, false, "bad name", "The virtual system name may hold only ASCII letters, digits, dots, underscores, and hyphens.")]
	[InlineData(null, true, false, "bad;name", "The virtual system name may hold only ASCII letters, digits, dots, underscores, and hyphens.")]
	[InlineData("say \"hi\"", true, false, "vsys1", "The commit comment must not contain control characters")]
	[InlineData("say \"hi\"", false, false, null, "The commit comment must not contain control characters")]
	public async Task CommitAsync_WithSeveralFaults_RefusesWithTheTextOfTheFirstFaultInTheOrderOfTheChecks(string? comment, bool partial, bool deviceAndNetwork, string? vsys, string expectedStart)
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		PaloAltoPanosDriver driver = new();
		PaloAltoPanosCommitOptions options = new()
		{
			Comment = comment,
			Partial = partial,
			ExcludeDeviceAndNetwork = deviceAndNetwork,
			Vsys = vsys,
		};

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => driver.CommitAsync(session, options, Ct));

		// Assert
		Assert.Equal("options", exception.ParamName);
		Assert.StartsWith(expectedStart, exception.Message, StringComparison.Ordinal);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that no refusal quotes the name of the virtual system: the name is text of the caller that may be a secret or a line of device output, so the message says which rule was broken and never what was written.
	/// </summary>
	/// <param name="partial">Whether the commit is partial.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task CommitAsync_WithAnInvalidVsysName_RefusesWithoutQuotingTheName(bool partial)
	{
		// Arrange
		const string NAME = "CANARY;reboot";
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		PaloAltoPanosDriver driver = new();

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => driver.CommitAsync(session, new PaloAltoPanosCommitOptions { Partial = partial, Vsys = NAME }, Ct));

		// Assert
		Assert.DoesNotContain("CANARY", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("reboot", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a commit with a comment and nothing else writes the line that the commit of the session writes for the same comment: a caller that passes the comment through the session and one that passes the options to the
	/// driver ask the device for the same commit.
	/// </summary>
	/// <param name="comment">The comment, or <see langword="null"/>.</param>
	/// <param name="expected">The commit line both of them write.</param>
	[Theory]
	[InlineData(null, "commit")]
	[InlineData("nightly", "commit description \"nightly\"")]
	public async Task CommitAsync_WithOnlyAComment_WritesTheLineOfTheCommitOfTheSession(string? comment, string expected)
	{
		// Arrange
		PanosScript viaSession = new();
		ScriptedDeviceTransport sessionTransport = viaSession.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", sessionTransport, _time);
		int sessionWritesAfterOpen = sessionTransport.Writes.Count;
		PanosScript viaOptions = new();
		ScriptedDeviceTransport optionsTransport = viaOptions.Attach(_time);
		await using DeviceSession optionsSession = await TestSessions.OpenAsync("paloalto_panos", optionsTransport, _time);
		int optionsWritesAfterOpen = optionsTransport.Writes.Count;
		PaloAltoPanosDriver driver = new();

		// Act
		await session.CommitAsync(comment, Ct);
		await driver.CommitAsync(optionsSession, new PaloAltoPanosCommitOptions { Comment = comment }, Ct);

		// Assert
		Assert.Equal([expected], viaSession.Commits);
		Assert.Equal([expected], viaOptions.Commits);
		Assert.Equal(sessionTransport.Writes.Skip(sessionWritesAfterOpen), optionsTransport.Writes.Skip(optionsWritesAfterOpen));
	}

	#endregion

	#region Plan

	/// <summary>
	/// Verifies, for a plain, a partial and an unlimited PAN-OS commit, every field of the plan: the line, the form, the wait, the marker of success (one, in any letter case), no question, no empty reply as success, no Enter
	/// before the line, and the configuration mode that the commit leaves.
	/// </summary>
	[Fact]
	public void PlanOf_ForAPlainAPartialAndAnUnlimitedCommit_HasEveryField()
	{
		// Arrange
		PaloAltoPanosDriver driver = new();

		// Act
		CommitPlan plain = driver.PlanOf(new PaloAltoPanosCommitOptions { Comment = "nightly", ReadTimeout = _wait });
		CommitPlan partial = driver.PlanOf(new PaloAltoPanosCommitOptions { Force = true, Partial = true, Vsys = "vsys1", NoVsys = false });
		CommitPlan unlimited = driver.PlanOf(new PaloAltoPanosCommitOptions { ReadTimeout = TimeSpan.Zero });

		// Assert
		AssertFields(plain, "commit description \"nightly\"", TimeSpan.FromSeconds(45));
		AssertFields(partial, "commit force partial vsys vsys1", TimeSpan.FromSeconds(120));
		AssertFields(unlimited, "commit", TimeSpan.FromDays(365));
	}

	#endregion

	#region Wait

	/// <summary>
	/// Verifies that a commit job longer than the read timeout fails with an unknown commit outcome (the job may still finish, so it is not a plain read timeout that a caller would retry), and that a longer read timeout lets the same commit
	/// succeed.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithLongCommitJob_NeedsALongEnoughReadTimeout()
	{
		// Arrange
		PanosScript shortTimeoutDevice = new() { CommitDuration = TimeSpan.FromMinutes(5) };
		ScriptedDeviceTransport shortTransport = shortTimeoutDevice.Attach(_time);
		await using DeviceSession shortSession = await TestSessions.OpenAsync("paloalto_panos", shortTransport, _time);

		PanosScript longTimeoutDevice = new() { CommitDuration = TimeSpan.FromMinutes(5) };
		ScriptedDeviceTransport longTransport = longTimeoutDevice.Attach(_time);
		await using DeviceSession longSession = await TestSessions.OpenAsync("paloalto_panos", longTransport, _time);
		PaloAltoPanosDriver longDriver = new();

		// Act
		Task<string> tooShort = shortSession.CommitAsync(null, Ct);
		string output = await longDriver.CommitAsync(longSession, new PaloAltoPanosCommitOptions { ReadTimeout = TimeSpan.FromMinutes(10) }, Ct);

		// Assert
		DeviceCommitOutcomeUnknownException unknown = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => tooShort);
		Assert.IsType<DeviceReadTimeoutException>(unknown.InnerException);
		Assert.Contains("Configuration committed successfully", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a read timeout below zero is refused when it is set, also through a <c>with</c> expression, and that the exception names the property: afterwards it would fail the reply read after the commit line is on the device, as
	/// an unclassified error instead of an unknown commit outcome.
	/// </summary>
	/// <param name="ticks">The negative timeout, in ticks.</param>
	[Theory]
	[InlineData(-10_000_000L)]
	[InlineData(-1L)]
	public void ReadTimeout_WhenNegative_ThrowsNamingTheProperty(long ticks)
	{
		// Arrange
		TimeSpan negative = TimeSpan.FromTicks(ticks);

		// Act
		ArgumentOutOfRangeException set = Assert.Throws<ArgumentOutOfRangeException>(() => new PaloAltoPanosCommitOptions { ReadTimeout = negative });
		ArgumentOutOfRangeException with = Assert.Throws<ArgumentOutOfRangeException>(() => new PaloAltoPanosCommitOptions() with { ReadTimeout = negative });

		// Assert
		Assert.Equal("ReadTimeout", set.ParamName);
		Assert.Equal("ReadTimeout", with.ParamName);
	}

	/// <summary>
	/// Verifies the default read timeout, 120 seconds, and that zero, which waits without a limit, is kept as given.
	/// </summary>
	[Fact]
	public void ReadTimeout_ByDefaultAndWhenZero_IsTwoMinutesAndZero()
	{
		// Act
		TimeSpan byDefault = new PaloAltoPanosCommitOptions().ReadTimeout;
		TimeSpan zero = new PaloAltoPanosCommitOptions { ReadTimeout = TimeSpan.Zero }.ReadTimeout;

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(120), byDefault);
		Assert.Equal(TimeSpan.Zero, zero);
	}

	#endregion

	#region Write gate

	/// <summary>
	/// Verifies that a gate that refuses on a partial scope stops the commit before it is written: the device is sent nothing, no commit is made, the refusal carries the reason code, and the shell state is still known.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheGateRefusesAPartialScope_WritesNothing()
	{
		// Arrange
		RecordingGate gate = RecordingGate.DenyingPartialScope();
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("paloalto_panos", _time, writeGate: gate));
		PaloAltoPanosDriver driver = new();
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => driver.CommitAsync(session, new PaloAltoPanosCommitOptions { Partial = true, ExcludeDeviceAndNetwork = true }, Ct));

		// Assert
		Assert.Contains(DENIED_CODE, refusal.Message, StringComparison.Ordinal);
		Assert.Empty(device.Commits);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a gate that refuses on a partial scope lets a plain commit run: the line is written, the commit is made and the gate is told of no part.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheGateRefusesPartialScopes_RunsAPlainCommit()
	{
		// Arrange
		RecordingGate gate = RecordingGate.DenyingPartialScope();
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("paloalto_panos", _time, writeGate: gate));
		PaloAltoPanosDriver driver = new();

		// Act
		await driver.CommitAsync(session, new PaloAltoPanosCommitOptions(), Ct);

		// Assert
		Assert.Contains("commit\n", transport.Writes);
		Assert.Equal(["commit"], device.Commits);
		Assert.NotEmpty(gate.Requests);
		Assert.DoesNotContain(gate.Requests.SelectMany(static request => request.Writes), static write => write.Commit is { PartialScope.Count: > 0 });
	}

	/// <summary>
	/// Verifies that an accepted partial commit goes through the session: the line is written and the gate is told the parts it names, in the order of the line.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAnAcceptedPartialCommit_WritesTheLineAndTellsTheGateTheParts()
	{
		// Arrange
		const string LINE = "commit partial vsys vsys1 device-and-network excluded";
		RecordingGate gate = new();
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("paloalto_panos", _time, writeGate: gate));
		PaloAltoPanosDriver driver = new();

		// Act
		await driver.CommitAsync(session, new PaloAltoPanosCommitOptions { Partial = true, Vsys = "vsys1", ExcludeDeviceAndNetwork = true }, Ct);

		// Assert
		Assert.Contains(LINE + "\n", transport.Writes);
		Assert.Equal([LINE], device.Commits);
		CommitDetail detail = Assert.Single(gate.Requests.SelectMany(static request => request.Writes).Select(static write => write.Commit).OfType<CommitDetail>());
		Assert.Equal(["vsys1", "device-and-network"], detail.PartialScope);
	}

	#endregion

	private static void AssertFields(CommitPlan plan, string line, TimeSpan timeout)
	{
		Assert.Equal(line, plan.Line);
		Assert.Equal(CommitVariant.Plain, plan.Variant);
		Assert.Equal(timeout, plan.Timeout);
		Assert.Equal([SUCCESS_PATTERN], plan.SuccessPatterns);
		Assert.False(plan.EmptyReplyIsSuccess);
		Assert.Empty(plan.Questions);
		Assert.False(plan.ProbePromptFirst);
		Assert.True(plan.LeavesMode);
	}

	/// <summary>A gate that records every request and answers with the function it was given; without one it allows everything.</summary>
	/// <param name="decide">Decides each request, or <see langword="null"/> to allow it.</param>
	private sealed class RecordingGate(Func<WriteGateRequest, CommandPolicyDecision>? decide = null) : ISessionWriteGate
	{
		private readonly List<WriteGateRequest> _requests = [];

		/// <summary>Gets the requests the gate got, in order.</summary>
		public List<WriteGateRequest> Requests => _requests;

		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			_requests.Add(request);
			return ValueTask.FromResult(decide is null ? CommandPolicyDecision.Allow() : decide(request));
		}

		/// <summary>Creates a gate that denies every request.</summary>
		/// <returns>The gate.</returns>
		public static RecordingGate Denying() => new(static _ => CommandPolicyDecision.Deny(DENIED_CODE));

		/// <summary>Creates a gate that denies a request when one of its writes names a part of a partial commit, and allows the rest.</summary>
		/// <returns>The gate.</returns>
		public static RecordingGate DenyingPartialScope() =>
			new(static request => request.Writes.Any(static write => write.Commit is { } detail && detail.PartialScope.Count > 0) ? CommandPolicyDecision.Deny(DENIED_CODE) : CommandPolicyDecision.Allow());
	}
}
