// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Admin;

/// <summary>
/// A running watch of the output of one session. Disposing it ends the watch.
/// </summary>
/// <remarks>
/// <para>
/// It carries what the programs of the session write, and nothing of what the client sends. The session never waits for
/// the watcher: output is held up to <see cref="SshServerAdministrationOptions.WatcherBufferSize"/> bytes, the oldest
/// is dropped when the watcher falls behind, and <see cref="Gaps"/> marks where.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshSessionWatch : IAsyncDisposable
{
	/// <summary>Gets the identifier of the watched connection.</summary>
	/// <value>As in the list of sessions.</value>
	string ConnectionId { get; }

	/// <summary>Gets the output of the session from the start of the watch.</summary>
	/// <value>A stream that only reads, and ends when the session ends or the watch is disposed.</value>
	Stream Output { get; }

	/// <summary>Gets where output was lost.</summary>
	/// <value>In the order of the output; empty when nothing was lost.</value>
	IReadOnlyList<SshSessionWatchGap> Gaps { get; }
}
