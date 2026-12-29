// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// The connections a server holds, and the means to end one of them.
/// </summary>
/// <remarks>
/// <para>
/// A connection is listed from the moment its carrier is accepted until it is closed. All members are safe to call from
/// several threads at once. Who may call them is for the caller to decide.
/// </para>
/// <para>
/// Specification: RFC 4253 section 11.1.
/// </para>
/// </remarks>
public interface ISshServerConnections
{
	/// <summary>Gets the connections that are open now.</summary>
	/// <returns>A copy, which does not change afterwards.</returns>
	IReadOnlyList<SshServerConnectionInfo> List();

	/// <summary>Disconnects one connection and ends what runs on it.</summary>
	/// <param name="connectionId">The <see cref="SshServerConnectionInfo.ConnectionId"/> of the connection.</param>
	/// <param name="reason">The reason sent to the client.</param>
	/// <param name="description">
	/// Text for the client, or <see langword="null"/> for none. It crosses to the client as it is, so it holds no secret.
	/// </param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete. Cancelling stops the wait;
	/// the connection still ends.
	/// </param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> when the connection is closed, and
	/// <see langword="false"/> when no open connection has the identifier.
	/// </returns>
	ValueTask<bool> DisconnectAsync(
		string connectionId,
		SshDisconnectReason reason = SshDisconnectReason.ByApplication,
		string? description = null,
		CancellationToken cancellationToken = default);
}
