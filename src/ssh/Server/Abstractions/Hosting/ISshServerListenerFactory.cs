// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// Opens the listener a server takes its connections from.
/// </summary>
/// <remarks>
/// <para>
/// A server has one. The built-in one listens on TCP as <see cref="SshServerListenOptions"/> says. A selected one takes
/// its place, and the server then opens no socket of its own. An instance is safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 4253 section 4.
/// </para>
/// </remarks>
public interface ISshServerListenerFactory
{
	/// <summary>Starts listening. The server calls it once each time it starts.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the listener, which the server disposes when it stops. When the
	/// call fails or is cancelled, nothing it opened stays open and the server does not start.
	/// </returns>
	ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default);
}
