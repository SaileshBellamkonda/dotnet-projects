// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The directory of the recordings that the replay protocol serves: the recording of each host, and the mode it is replayed in.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="TestProtocolBuilderExtensions.UseReplayProtocol"/> registers one directory for the container, however often it is called, and a session over the replay protocol replays the recording of the host of its call, from the start, whichever credential domain it runs in.
/// A host without a recording is refused with a fixed message when the connection is opened.
/// </para>
/// <para>A recording is checked when it is set, so a recording that cannot be replayed fails the test that sets it and not a session later. Recordings for different hosts can be set from several threads at once.</para>
/// </remarks>
public sealed class ReplayRecordings
{
	private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Sets the recording that sessions to a host replay, replacing the recording the host had.</summary>
	/// <param name="host">The host name or address of the device, as a call names it; hosts are compared without regard to case.</param>
	/// <param name="recording">The recording of a command-line session.</param>
	/// <param name="mode">How strictly a session has to repeat what the recording says it wrote.</param>
	/// <exception cref="ArgumentNullException"><paramref name="host"/> or <paramref name="recording"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="host"/> is empty or white space.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a member of <see cref="ReplayMode"/>.</exception>
	/// <exception cref="InvalidDataException">The recording cannot be replayed (see <see cref="ReplayTransport"/>); the message is fixed and the directory is unchanged.</exception>
	public void Set(string host, SessionRecording recording, ReplayMode mode)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(host);
		ArgumentNullException.ThrowIfNull(recording);
		RequireMode(mode);

		_ = ReplayScript.Compile(recording, mode, SecretMasker.Empty);
		_entries[host] = new Entry(recording, mode);
	}

	/// <summary>Checks that a mode is a member of <see cref="ReplayMode"/>.</summary>
	/// <param name="mode">The mode.</param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a member of <see cref="ReplayMode"/>.</exception>
	internal static void RequireMode(ReplayMode mode)
	{
		if (!Enum.IsDefined(mode))
		{
			throw new ArgumentOutOfRangeException(nameof(mode), "The replay mode is not one of the modes of ReplayMode.");
		}
	}

	/// <summary>Gets the recording of a host.</summary>
	/// <param name="host">The host of the call.</param>
	/// <param name="recording">Receives the recording.</param>
	/// <param name="mode">Receives the mode.</param>
	/// <returns><see langword="true"/> when the host has a recording.</returns>
	internal bool TryGet(string host, [NotNullWhen(true)] out SessionRecording? recording, out ReplayMode mode)
	{
		if (_entries.TryGetValue(host, out Entry? entry))
		{
			recording = entry.Recording;
			mode = entry.Mode;
			return true;
		}

		recording = null;
		mode = ReplayMode.Strict;
		return false;
	}

	private sealed record Entry(SessionRecording Recording, ReplayMode Mode);
}
