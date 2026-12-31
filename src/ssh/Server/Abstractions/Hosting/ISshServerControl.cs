// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>Changes the configuration of a running server and drains it.</summary>
/// <remarks>
/// <para>
/// Administration uses it. It checks nobody's right to do so and records nothing: whoever calls it does both.
/// </para>
/// <para>
/// Specification: RFC 4253 section 11.1.
/// </para>
/// </remarks>
public interface ISshServerControl
{
	/// <summary>Builds and checks a configuration without using it.</summary>
	/// <param name="configuration">
	/// The services of a container in which the server of the same name was set up anew. The server takes it over: it is
	/// disposed when the check fails, when the result is disposed without being applied, and, once applied, when a later
	/// configuration has replaced it and no connection uses it.
	/// </param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the configuration, which the caller applies or not, and disposes.
	/// </returns>
	/// <remarks>
	/// It does what the start of a host does: it validates the options, runs the start-up checks, makes what is
	/// registered and reads the host keys. It fails as they fail. The server keeps what it listens on, and it keeps the
	/// failures its built-in guard counted. A server that was never started refuses, as its start would not use the result.
	/// A configuration that gains or loses operating system accounts or separation is refused: only a start decides them.
	/// </remarks>
	/// <exception cref="InvalidOperationException">
	/// Thrown when the server has not started, drains or has stopped, or when the configuration changes whether the server
	/// has operating system accounts or is separated.
	/// </exception>
	ValueTask<ISshPreparedConfiguration> PrepareAsync(IServiceProvider configuration, CancellationToken cancellationToken = default);

	/// <summary>Stops accepting connections and ends those that exist.</summary>
	/// <param name="deadline">When it is cancelled, the connections that are left are disconnected.</param>
	/// <returns>A <see cref="Task"/> that completes when no connection is left.</returns>
	/// <remarks>
	/// Connections that have not authenticated are disconnected at once, and new session channels and new requests to
	/// listen for TCP or Unix socket forwarding are refused; what is forwarded already, a cancel and new forwarding connects are as before. A
	/// stop of the server meanwhile waits for the same end, and its token can bring it about sooner.
	/// </remarks>
	Task DrainAsync(CancellationToken deadline);
}
