// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// A real SSH server (the in-process server of <see cref="ScriptedSshServer"/>, loopback only) whose shell is played from a recorded transcript instead of a simulator: a client that connects and writes what the recording says the session wrote reads what the recording says the device sent.
/// </summary>
/// <remarks>
/// <para>
/// <b>What it serves.</b> Every accepted shell gets its own <see cref="ReplayTransport"/> over the recording, so a connection replays the recording from its start, whatever the connections before it did. The transport is the one that the replay protocol uses, driven by the server the way the
/// server drives a simulator: the shell pump turns what the client typed into lines and writes each line, the transport releases the recorded reads a recorded distance after the write that earns them, and the pump sends them. Nothing of the replay is written again here; the server only connects the
/// recording to the SSH connection.
/// </para>
/// <para>
/// <b>Time.</b> The transport runs on a manual clock that the pump advances, so a delay that the recording shows costs no real time. The pump runs that clock for a bounded window after each line and a read that is due later than the window is not delivered until another line arrives, which a
/// client that waits for the prompt never sends. The server therefore gives the pump a window that covers the longest delay of the recording (<see cref="WindowFor"/>) unless the options ask for more.
/// </para>
/// <para>
/// <b>A mismatch.</b> A line that the recording does not expect (see <see cref="ReplayMode"/>) ends the channel of that connection: the shell sends the end of the file and closes the channel. The diff of the line, which the replay transport masks with the secrets of the server, is in
/// <see cref="Mismatches"/>. It is not sent to the client, and it is not an error of the server (<see cref="ScriptedSshServer.Errors"/> stays empty). The other connections are not affected.
/// </para>
/// <para>
/// <b>Secrets.</b> The text of the client is masked before it is compared and before it appears in a diff, with the passwords of the accounts of the server and the secrets the caller names; a recording made with the secrets masked therefore equals what a client writes with them.
/// </para>
/// <para>
/// <b>What it cannot serve.</b> The pump of the shell hands the transport whole lines, with the line ending normalized to a line feed, so a write of the recording that does not end its line (a lone key press, the interrupt key) reaches the transport only when its line is complete, and strict mode
/// cannot match a recording that holds a carriage return. The recording is a command-line session; the SSH login is not part of it, and the server accepts the accounts of its options. A recording of the end of a device that hangs up is not representable: a recorded close is the close of
/// the recorded session, so the channel stays open until the client closes it.
/// </para>
/// </remarks>
internal sealed class ReplaySshServer : IAsyncDisposable
{
	// The least window: the window of the scripted server by default.
	private static readonly TimeSpan _minimumWindow = TimeSpan.FromSeconds(2);

	// What is added to the longest delay of the recording so that the read of that delay is inside the window and not at its edge.
	private static readonly TimeSpan _margin = TimeSpan.FromSeconds(1);

	// Every idle line costs one window of the six hours that the transport lets its clock run, so the window is bounded.
	private static readonly TimeSpan _maximumWindow = TimeSpan.FromMinutes(15);

	/// <summary>Starts a replay server on a free loopback port.</summary>
	/// <param name="recording">The recording of a command-line session to serve.</param>
	/// <param name="mode">How strictly a client has to repeat what the recording says the session wrote.</param>
	/// <param name="secrets">The secrets, besides the passwords of the accounts, that a client may write and that the text of a diff is masked with; <see langword="null"/> for none.</param>
	/// <param name="options">The behaviour switches of the server; <see langword="null"/> for the defaults. Its output window is raised to the one the recording needs (<see cref="WindowFor"/>).</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the running server.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="recording"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a member of <see cref="ReplayMode"/>.</exception>
	/// <exception cref="InvalidDataException">The recording cannot be replayed; the message is fixed and quotes nothing of the recording, and no port was taken.</exception>
	/// <exception cref="SocketException">The server could not bind a port (see <see cref="ScriptedSshServer"/>).</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned replay server owns the scripted server and disposes it.")]
	public static async Task<ReplaySshServer> StartAsync(SessionRecording recording, ReplayMode mode = ReplayMode.Tolerant, IEnumerable<string?>? secrets = null, ScriptedServerOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(recording);

		// The directory of the replay protocol checks a recording when it is set, with the messages of the transport; a recording that is refused fails here and not in a pump.
		new ReplayRecordings().Set("validation", recording, mode);

		ScriptedServerOptions given = options ?? new ScriptedServerOptions();
		TimeSpan window = TimeSpan.FromTicks(Math.Max(given.DelayedOutputWindow.Ticks, WindowFor(recording).Ticks));
		ScriptedServerOptions effective = given with { DelayedOutputWindow = window };
		SecretMasker masker = new([.. effective.Accounts.Values, .. secrets ?? []]);
		ScriptedSshServer server = await ScriptedSshServer.OverAsync(time => new ReplayTransport(recording, mode, time, masker), effective, cancellationToken).ConfigureAwait(false);
		return new ReplaySshServer(server, window);
	}

	private ReplaySshServer(ScriptedSshServer server, TimeSpan window)
	{
		Server = server;
		Window = window;
	}

	/// <summary>Gets the SSH server that the clients connect to: its port and endpoint, its host key, and what it counts (connections, errors).</summary>
	public ScriptedSshServer Server { get; }

	/// <summary>Gets how long the pump of a shell runs the manual clock after each line: the window of the options, raised to <see cref="WindowFor"/> when the recording needs more.</summary>
	internal TimeSpan Window { get; }

	/// <summary>Gets the diffs of the lines that the recording did not expect, one entry for each connection that was ended by one; see the remarks of the class.</summary>
	public IReadOnlyList<string> Mismatches => Server.Mismatches;

	/// <summary>
	/// Gets how long the pump of a shell has to run the manual clock after each line so that every read of a recording is delivered: the longest delay of a read (counted from the start of the session for a read before the first write, and from the write that precedes it for every other
	/// read, as the replay transport counts it) plus one second, never less than two seconds and never more than fifteen minutes.
	/// </summary>
	/// <param name="recording">The recording.</param>
	/// <returns>The window.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="recording"/> is <see langword="null"/>.</exception>
	internal static TimeSpan WindowFor(SessionRecording recording)
	{
		ArgumentNullException.ThrowIfNull(recording);

		TimeSpan longest = TimeSpan.Zero;
		TimeSpan? lastWrite = null;
		foreach (TranscriptEntry entry in recording.Entries)
		{
			if (string.IsNullOrEmpty(entry.Text))
			{
				continue;
			}

			if (entry.Direction == TranscriptDirection.Write)
			{
				lastWrite = entry.Offset;
			}
			else if (entry.Direction == TranscriptDirection.Read)
			{
				TimeSpan delay = lastWrite is { } write ? entry.Offset - write : entry.Offset;
				if (delay > longest)
				{
					longest = delay;
				}
			}
		}

		TimeSpan window = longest + _margin;
		return window < _minimumWindow ? _minimumWindow : window > _maximumWindow ? _maximumWindow : window;
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => Server.DisposeAsync();
}
