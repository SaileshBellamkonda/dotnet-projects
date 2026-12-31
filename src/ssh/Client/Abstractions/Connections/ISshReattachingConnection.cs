// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Connections;

/// <summary>
/// A connection that can take up a session which already runs on the server.
/// </summary>
/// <remarks>
/// <para>
/// Nothing is started by it, so the operation middleware of the client is not asked again: it judged the session when
/// the session was started. The channel is recorded as any other is.
/// </para>
/// <para>
/// It takes the open of an attach to a held resumable session and nothing else: no forwarding, no new session and no
/// other channel type. The server gives a held session only to who sends the secret it gave when the session was
/// started. What is started on the channel afterwards is judged as on any session.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshReattachingConnection : ISshConnection
{
	/// <summary>Opens the channel that takes up a running session.</summary>
	/// <param name="channelType">The channel type of a resumable session.</param>
	/// <param name="options">
	/// The settings of the channel: the data of an attach, <see cref="SshChannelOptions.IsSession"/> set and the sizes. No
	/// other setting is taken.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the channel.</returns>
	/// <exception cref="ArgumentException">
	/// Thrown, before anything is recorded or sent, when the type and the options are not those of an attach.
	/// </exception>
	/// <exception cref="SshChannelOpenException">Thrown when the server refuses the channel.</exception>
	ValueTask<ISshChannel> ReattachSessionAsync(string channelType, SshChannelOptions options, CancellationToken cancellationToken = default);
}
