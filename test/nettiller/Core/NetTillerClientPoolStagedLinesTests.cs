// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the pool and of configuration lines that wait for a commit: a session that holds such lines is not given to a later call, whose commit would apply them too. Closing it removes the lines only where the candidate is private to the
/// session; a shared candidate keeps them on the device.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerClientPoolStagedLinesTests
{
	// The lines of the first call leave the configuration mode themselves, so the session ends the call at a prompt that the pool accepts.
	private static readonly string[] _staged = ["set first", "exit"];

	private static readonly string[] _second = ["set second"];

	private static readonly ConfigOptions _stage = new() { ExitConfigMode = false };

	private static readonly ConfigOptions _commit = new() { CommitAfter = true };

	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies, on a candidate private to the session that leaving configuration mode keeps, that the commit of a later call does not apply the lines an earlier call left uncommitted: the session that holds them is closed instead of pooled, and
	/// the device drops them with it.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterACallThatLeftUncommittedLines_UsesAnotherSessionAndCommitsOnlyItsOwn()
	{
		// Arrange: each connection has its own candidate.
		List<CandidateDevice> sessions = [];
		CandidateFactory connections = new(() =>
		{
			CandidateDevice session = new(_time);
			sessions.Add(session);
			return session.Transport;
		});
		using ClientRig rig = Rig(connections, CandidateLifetime.Session);
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		_ = await rig.Client.SendConfigAsync(ClientRig.Target, _staged, _stage, cancellationToken).ConfigureAwait(true);

		// Act
		_ = await rig.Client.SendConfigAsync(ClientRig.Target, _second, _commit, cancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(_second, sessions.SelectMany(static session => session.Running));
		Assert.Equal(2, connections.Connections);
	}

	/// <summary>
	/// Verifies that a session that committed what it wrote is still pooled and serves the next call.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterACallThatCommitted_ReusesTheSession()
	{
		// Arrange
		CandidateDevice device = new(_time);
		CandidateFactory connections = new(() => device.Transport);
		using ClientRig rig = Rig(connections, CandidateLifetime.Session);
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		_ = await rig.Client.SendConfigAsync(ClientRig.Target, ["set first"], _commit, cancellationToken).ConfigureAwait(true);

		// Act
		_ = await rig.Client.SendConfigAsync(ClientRig.Target, _second, _commit, cancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(["set first", "set second"], device.Running);
		Assert.Equal(1, connections.Connections);
	}

	/// <summary>
	/// Records the hazard that closing the session does not remove: on a shared candidate the lines stay on the device, and the commit of a later ordinary send applies them with its own.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnASharedCandidate_TheLinesOfAnEarlierCallStayAndTheNextCommitAppliesThem()
	{
		// Arrange
		CandidateDevice device = new(_time);
		CandidateFactory connections = new(device.Attach);
		using ClientRig rig = Rig(connections, CandidateLifetime.Shared);
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		_ = await rig.Client.SendConfigAsync(ClientRig.Target, _staged, _stage, cancellationToken).ConfigureAwait(true);

		// Act
		_ = await rig.Client.SendConfigAsync(ClientRig.Target, _second, _commit, cancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(["set first", "set second"], device.Running);
		Assert.Equal(2, connections.Connections);
	}

	/// <summary>
	/// Verifies that a send that asks to discard a rejected candidate is refused on a shared candidate that holds the lines of an earlier call: nothing of it is written, committed or discarded.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnASharedCandidate_ASendThatMayDiscardIsRefusedWhileTheLinesArePending()
	{
		// Arrange
		CandidateDevice device = new(_time);
		CandidateFactory connections = new(device.Attach);
		using ClientRig rig = Rig(connections, CandidateLifetime.Shared);
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		_ = await rig.Client.SendConfigAsync(ClientRig.Target, _staged, _stage, cancellationToken).ConfigureAwait(true);

		// Act
		ConfigOptions mayDiscard = _commit with { DiscardCandidateOnError = true, ErrorPattern = "^% Error" };
		DeviceUnsupportedException refused = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(ClientRig.Target, _second, mayDiscard, cancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Contains("already holds uncommitted changes", refused.Message, StringComparison.Ordinal);
		Assert.Empty(device.Running);
		Assert.Equal(["set first"], device.Candidate);
		Assert.Equal(0, device.Discards);
	}

	private ClientRig Rig(CandidateFactory connections, CandidateLifetime lifetime)
	{
		PlatformDescriptor plain = CandidateDescriptors.Base();
		PlatformDescriptor descriptor = plain with
		{
			// A shared candidate cannot declare that a rejected send discards everything.
			Commit = plain.Commit with { Lifetime = lifetime, DiscardOnExit = false, DiscardCommand = "discard", CandidateDiffCommand = "diff", Reject = lifetime == CandidateLifetime.Shared ? RejectModel.KeepsAccepted : plain.Commit.Reject },
		};

		return new ClientRig(
			options =>
			{
				options.DeviceType = descriptor.Name;
				options.SessionPoolEnabled = true;
				options.SessionPoolIdleTimeout = TimeSpan.FromMinutes(1);
				options.SessionPoolMaxLifetime = TimeSpan.FromMinutes(5);
			},
			registry: DescriptorDriver.RegistryOf(descriptor),
			sessions: new DeviceSessionFactory([connections]),
			time: _time);
	}

	private sealed class CandidateFactory(Func<ScriptedDeviceTransport> attach) : IDeviceTransportFactory
	{
		public int Connections { get; private set; }

		public string Name => TestProtocols.SSH;

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session that receives the transport owns and disposes it.")]
		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
		{
			Connections++;
			return ValueTask.FromResult<IDeviceTransport>(attach());
		}
	}
}
