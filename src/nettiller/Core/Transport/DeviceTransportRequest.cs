// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// What an <see cref="IDeviceTransportFactory"/> needs to open one connection: the endpoint, the resolved credentials, the timeouts and limits, and the clock and logger
/// of the caller.
/// </summary>
/// <remarks>
/// <para>
/// The request is the resolved, transport-neutral form of a connection: the client has merged the target, the credential sources and the options of the credential domain
/// before it builds one, so a factory never looks up credentials or defaults. It carries no type of a wire library, so the SSH package, the Telnet package and a third-party
/// transport all read the same members and ignore the ones that do not apply to them (Telnet has no key and no pseudo-terminal size).
/// </para>
/// <para>
/// Transport-specific settings (the host-key pins of SSH, the opt-in of Telnet) belong to the options of the package that serves the transport, not to this type.
/// The request holds secrets: <see cref="ToString"/> is redacted, and a factory never writes a member to a log, an exception message or a metric tag.
/// </para>
/// <para>Instances are immutable; build one with an object initializer. <see cref="Validate"/> reports every problem at once.</para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class DeviceTransportRequest
{
	/// <summary>The default for <see cref="TerminalType"/>.</summary>
	public const string DEFAULT_TERMINAL_TYPE = "vt100";

	/// <summary>The default for <see cref="TerminalColumns"/>.</summary>
	public const int DEFAULT_TERMINAL_COLUMNS = 511;

	/// <summary>The default for <see cref="TerminalRows"/>.</summary>
	public const int DEFAULT_TERMINAL_ROWS = 1000;

	private const int MAX_PORT = 65535;

	// The longest wait that the time source of a transport can take (Task.WaitAsync and CancellationTokenSource refuse a delay above uint.MaxValue - 1 milliseconds); the options validator and the closer use the same bound.
	private static readonly TimeSpan _maxCloseTimeout = TimeSpan.FromMilliseconds(int.MaxValue);

	/// <summary>Gets the device host name or address.</summary>
	/// <value>A non-empty host name or IP address.</value>
	public required string Host { get; init; }

	/// <summary>Gets the TCP port of the device.</summary>
	/// <value>A port from 1 to 65535. The core holds no default port: the port is the one the resolution of the call decided (the default port of a protocol is part of its <see cref="TransportDescriptor"/>).</value>
	public required int Port { get; init; }

	/// <summary>Gets the device type the connection serves.</summary>
	/// <value>The registry key of the platform, for example <c>linux</c>. Used in diagnostics only; it never selects a transport.</value>
	public required string DeviceType { get; init; }

	/// <summary>Gets the login user name.</summary>
	/// <value>The user name, or <see langword="null"/> when the transport logs in without one (a Telnet device that asks for a password only).</value>
	public string? Username { get; init; }

	/// <summary>Gets the login password.</summary>
	/// <value>The password, or <see langword="null"/>.</value>
	public string? Password { get; init; }

	/// <summary>Gets an in-memory private key (PEM or OpenSSH text) for key authentication.</summary>
	/// <value>The key text, or <see langword="null"/>.</value>
	public string? PrivateKey { get; init; }

	/// <summary>Gets the path of a private key file for key authentication.</summary>
	/// <value>A file path, or <see langword="null"/>.</value>
	public string? PrivateKeyPath { get; init; }

	/// <summary>Gets the passphrase of an encrypted private key.</summary>
	/// <value>The passphrase, or <see langword="null"/>.</value>
	public string? PrivateKeyPassphrase { get; init; }

	/// <summary>Gets the longest time to establish the connection and authenticate.</summary>
	/// <value>A positive duration; 30 seconds by default.</value>
	public TimeSpan ConnectionTimeout { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the longest time the teardown of the connection is waited for before it is abandoned.</summary>
	/// <value>A positive duration of at most <see cref="int.MaxValue"/> milliseconds (about 24.8 days); 10 seconds by default.</value>
	/// <remarks>A close is never unbounded: a teardown that does not finish in this time is abandoned, counted and logged, and the caller continues. <see cref="Validate"/> refuses a larger value, so a transport can hand it to a wait unchanged.</remarks>
	public TimeSpan SessionCloseTimeout { get; init; } = NetTillerOptions.DefaultSessionCloseTimeout;

	/// <summary>Gets the most characters of device output the transport holds for a reader that does not keep up.</summary>
	/// <value>A positive number of characters; 16 Mi characters by default.</value>
	/// <remarks>A transport that had to drop output fails the next read with a <see cref="DeviceOutputLimitExceededException"/>.</remarks>
	public int MaxBufferedOutputLength { get; init; } = NetTillerOptions.DEFAULT_MAX_BUFFERED_OUTPUT_LENGTH;

	/// <summary>Gets the text encoding that encodes writes and decodes reads.</summary>
	/// <value>UTF-8 by default.</value>
	public Encoding Encoding { get; init; } = Encoding.UTF8;

	/// <summary>Gets the terminal type to request for the interactive channel.</summary>
	/// <value>A non-empty terminal name; <c>vt100</c> by default. Ignored by transports without a pseudo-terminal.</value>
	public string TerminalType { get; init; } = DEFAULT_TERMINAL_TYPE;

	/// <summary>Gets the width of the requested pseudo-terminal.</summary>
	/// <value>A positive number of columns; 511 by default (a wide terminal keeps the device from wrapping long lines).</value>
	public int TerminalColumns { get; init; } = DEFAULT_TERMINAL_COLUMNS;

	/// <summary>Gets the height of the requested pseudo-terminal.</summary>
	/// <value>A positive number of rows; 1000 by default (a tall terminal keeps the device from paging).</value>
	public int TerminalRows { get; init; } = DEFAULT_TERMINAL_ROWS;

	/// <summary>Gets the time source for every timeout and duration of the connection.</summary>
	/// <value><see cref="TimeProvider.System"/> by default.</value>
	public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

	/// <summary>Gets the logger for the diagnostics of the connection.</summary>
	/// <value>A logger, or <see langword="null"/> for none. The transport logs fixed messages with the endpoint, never credentials and never device text.</value>
	public ILogger? Logger { get; init; }

	/// <summary>Gets whether the connection opens the interactive channel.</summary>
	/// <value><see langword="true"/> by default. <see langword="false"/> asks for a channel-only connection.</value>
	/// <remarks>
	/// <para>
	/// A channel-only connection is established and authenticated exactly like any other (same credentials, host-key decision, jump host, algorithms and timeouts), but no interactive channel is opened
	/// on it, so the channels that are opened afterwards through the capabilities of the transport (the exec channel of a file transfer) are the only ones it carries. A device that accepts one
	/// channel per connection (<see cref="PlatformDescriptor.SupportsMultipleChannels"/> is <see langword="false"/>) serves a file transfer only on such a connection.
	/// </para>
	/// <para>
	/// The transport that a factory returns for it has nothing to read and nothing to write: <see cref="IDeviceTransport.WriteAsync"/> fails with a <see cref="DeviceUnsupportedException"/> and
	/// <see cref="IDeviceTransport.ReadAvailable"/> returns the empty string. A factory that cannot open a connection without an interactive channel (a Telnet connection is one) refuses the request
	/// with a <see cref="DeviceUnsupportedException"/> and opens nothing.
	/// </para>
	/// </remarks>
	public bool OpenShell { get; init; } = true;

	/// <summary>Gets the callback invoked with the device type when the teardown of the connection is abandoned.</summary>
	/// <value>A callback, or <see langword="null"/>. The client uses it to count abandoned closes; a failure of the callback is ignored.</value>
	public Action<string>? OnSessionCloseAbandoned { get; init; }

	/// <summary>Finds every problem with the request.</summary>
	/// <returns>One short fixed message per problem, naming the member and never its value; empty when the request is valid.</returns>
	/// <remarks>All problems are reported, not only the first. A factory that is handed an invalid request refuses it before it opens anything.</remarks>
	public IReadOnlyList<string> Validate()
	{
		List<string> problems = [];

		if (string.IsNullOrWhiteSpace(Host))
		{
			problems.Add($"{nameof(Host)}: must not be empty.");
		}

		if (Port is < 1 or > MAX_PORT)
		{
			problems.Add($"{nameof(Port)}: must be from 1 to {MAX_PORT}.");
		}

		if (string.IsNullOrWhiteSpace(DeviceType))
		{
			problems.Add($"{nameof(DeviceType)}: must not be empty.");
		}

		if (ConnectionTimeout <= TimeSpan.Zero)
		{
			problems.Add($"{nameof(ConnectionTimeout)}: must be positive.");
		}

		if (SessionCloseTimeout <= TimeSpan.Zero)
		{
			problems.Add($"{nameof(SessionCloseTimeout)}: must be positive.");
		}
		else if (SessionCloseTimeout > _maxCloseTimeout)
		{
			problems.Add($"{nameof(SessionCloseTimeout)}: must be at most {int.MaxValue} milliseconds.");
		}

		if (MaxBufferedOutputLength < 1)
		{
			problems.Add($"{nameof(MaxBufferedOutputLength)}: must be at least 1.");
		}

		if (Encoding is null)
		{
			problems.Add($"{nameof(Encoding)}: must not be null.");
		}

		if (string.IsNullOrWhiteSpace(TerminalType))
		{
			problems.Add($"{nameof(TerminalType)}: must not be empty.");
		}

		if (TerminalColumns < 1)
		{
			problems.Add($"{nameof(TerminalColumns)}: must be at least 1.");
		}

		if (TerminalRows < 1)
		{
			problems.Add($"{nameof(TerminalRows)}: must be at least 1.");
		}

		if (TimeProvider is null)
		{
			problems.Add($"{nameof(TimeProvider)}: must not be null.");
		}

		return problems;
	}

	/// <inheritdoc/>
	public override string ToString() => "DeviceTransportRequest { redacted }";
}
