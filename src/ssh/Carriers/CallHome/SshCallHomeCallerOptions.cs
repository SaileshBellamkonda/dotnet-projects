// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Carriers.CallHome;

/// <summary>
/// Where a server calls, and how it keeps that connection.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 8071 section 4.1.
/// </para>
/// </remarks>
public sealed class SshCallHomeCallerOptions
{
	/// <summary>Gets the name or address of the client that is called.</summary>
	/// <value>A host name or an IP address.</value>
	public required string Host { get; init; }

	/// <summary>Gets or sets the port that is called.</summary>
	/// <value>0, the default, is no port: the caller does not start without one.</value>
	public int Port { get; set; }

	/// <summary>Gets or sets how often a keepalive is sent on a served connection.</summary>
	/// <value>30 seconds by default.</value>
	public TimeSpan KeepaliveInterval { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets after how many intervals without an answer to a keepalive the connection is closed.</summary>
	/// <value>3 by default. No further keepalive is sent while one waits for its answer.</value>
	public int MaximumMissedKeepalives { get; set; } = 3;

	/// <summary>Gets or sets how long the first wait before calling again is.</summary>
	/// <value>1 second by default. Each further wait is twice the one before, until a call succeeds.</value>
	public TimeSpan ReconnectDelay { get; set; } = TimeSpan.FromSeconds(1);

	/// <summary>Gets or sets the longest wait before calling again, not counting the random part.</summary>
	/// <value>30 seconds by default.</value>
	public TimeSpan MaximumReconnectDelay { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the source of the random part of each wait.</summary>
	/// <value>
	/// Returns a number from 0 up to 1, and that part of the wait is added to it, so that many servers do not call at the
	/// same moment. A random source by default.
	/// </value>
	public Func<double> Jitter { get; set; } = Random.Shared.NextDouble;

	/// <summary>Gets or sets how long opening the connection to the client can take.</summary>
	/// <value>30 seconds by default.</value>
	public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets how long the called client has to authenticate.</summary>
	/// <value>10 minutes by default.</value>
	public TimeSpan AuthenticationTimeout { get; set; } = TimeSpan.FromMinutes(10);

	/// <summary>Gets or sets the clock of the waits and time limits.</summary>
	/// <value>The system clock by default.</value>
	public TimeProvider TimeProvider { get; set; } = TimeProvider.System;

	/// <summary>Gets or sets where calls and their failures are written.</summary>
	/// <value><see langword="null"/>, the default, writes nothing.</value>
	public ILogger? Logger { get; set; }
}
