// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Fully resolved options for opening one device session.
/// </summary>
/// <remarks>
/// <para>
/// This is the connection-time counterpart of <see cref="NetTillerOptions"/> after target, credential, and option
/// resolution: it carries every connection setting (host, port, device type, credentials, timeouts) plus the runtime
/// services the engine needs (<see cref="TimeProvider"/>, parser, logger, meter factory, transcript, driver registry).
/// Instances are immutable; build one with an object initializer.
/// </para>
/// <para>
/// The session engine itself (<see cref="DeviceSession"/>) reads the device type, credentials needed for privilege
/// escalation, timeouts, transcript, parser, time provider, logger, and driver registry. The remaining connection
/// fields (port, keys, encoding) are consumed by the transport that opens the channel. What only one wire protocol
/// needs (the host-key pins and the jump host of SSH, the opt-in of Telnet) is an option of that protocol's package.
/// </para>
/// <para>
/// The type never prints credentials: <see cref="ToString"/> is redacted.
/// </para>
/// </remarks>
public sealed class DeviceConnectionOptions
{
	private const string OUTPUT_NEW_LINE_MESSAGE =
		"The output line separator must hold a line feed: the session finds the end of a line, and with it the prompt, by the line feed, so without one a command read to the prompt would time out.";

	/// <summary>Gets the device host name or address.</summary>
	/// <value>A non-empty host name or IP address.</value>
	public required string Host { get; init; }

	/// <summary>Gets the TCP port.</summary>
	/// <value>A port from 1 to 65535. It is required: the core holds no default port, because the default belongs to the session protocol (see <see cref="Transport"/>).</value>
	/// <remarks>The client sets it from the resolution of the call: the port of the target, else <see cref="NetTillerOptions.Port"/>, else the default port of the protocol of the credential domain. Code that opens a session itself states the port it wants.</remarks>
	public required int Port { get; init; }

	/// <summary>Gets the device type key that selects the driver (for example <c>cisco_ios</c>).</summary>
	/// <value>A device type registered in the <see cref="DriverRegistry"/>.</value>
	public required string DeviceType { get; init; }

	/// <summary>Gets the login user name.</summary>
	/// <value>The user name, or <see langword="null"/>.</value>
	public string? Username { get; init; }

	/// <summary>Gets the login password.</summary>
	/// <value>The password, or <see langword="null"/>.</value>
	public string? Password { get; init; }

	/// <summary>Gets the enable (privilege escalation) secret.</summary>
	/// <value>The secret, or <see langword="null"/>.</value>
	public string? PrivilegedModeSecret { get; init; }

	/// <summary>Gets an in-memory private key (PEM text) for key authentication.</summary>
	/// <value>The key text, or <see langword="null"/>.</value>
	public string? PrivateKey { get; init; }

	/// <summary>Gets the path of a private key file for key authentication.</summary>
	/// <value>A file path, or <see langword="null"/>.</value>
	public string? PrivateKeyPath { get; init; }

	/// <summary>Gets the passphrase of an encrypted private key.</summary>
	/// <value>The passphrase, or <see langword="null"/>.</value>
	public string? PrivateKeyPassphrase { get; init; }

	/// <summary>Gets the maximum time to establish the transport connection and authenticate.</summary>
	/// <value>Defaults to 30 seconds.</value>
	public TimeSpan ConnectionTimeout { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the maximum time to wait for the connection of a session to close before the close is abandoned.</summary>
	/// <value>Defaults to 10 seconds. A value that is not positive (or is longer than <c>int.MaxValue</c> milliseconds) is replaced by the default: a close is never unbounded.</value>
	/// <remarks>See <see cref="NetTillerOptions.SessionCloseTimeout"/> for what an abandoned close means. The same limit bounds each call to a session transcript sink.</remarks>
	public TimeSpan SessionCloseTimeout { get; init; } = NetTillerOptions.DefaultSessionCloseTimeout;

	/// <summary>Gets the callback invoked with the device type when closing a connection is abandoned after <see cref="SessionCloseTimeout"/>.</summary>
	/// <value>A callback, or <see langword="null"/>. Set by the client, which counts the abandonment; it never throws into the close.</value>
	internal Action<string>? OnSessionCloseAbandoned { get; init; }

	/// <summary>Gets or sets what makes the masker of the secrets of the call, for the text of a failure that the session records.</summary>
	/// <value>Set by the client once the credentials are resolved; <see langword="null"/> for options that the client did not build.</value>
	internal Func<SecretMasker>? FailureSecrets { get; set; }

	/// <summary>Gets the redaction of the device text that the session hands to its caller.</summary>
	/// <value>The redaction, or <see langword="null"/> (the default) when the text is handed over as the device printed it. Set by the client of a credential domain that redacts command output (<see cref="NetTillerOptions.RedactCommandOutput"/>).</value>
	internal ConfigRedaction? OutputRedaction { get; init; }

	/// <summary>Gets the default maximum time to wait for output of a command.</summary>
	/// <value>A non-negative <see cref="TimeSpan"/>; <see cref="TimeSpan.Zero"/> waits without a limit. Defaults to 10 seconds.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is negative.</exception>
	public TimeSpan ReadTimeout
	{
		get;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero, nameof(ReadTimeout));
			field = value;
		}
	} = TimeSpan.FromSeconds(10);

	/// <summary>Gets the default maximum time to wait while sending configuration.</summary>
	/// <value>A non-negative <see cref="TimeSpan"/>; <see cref="TimeSpan.Zero"/> waits without a limit. Defaults to 15 seconds.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is negative.</exception>
	public TimeSpan ConfigReadTimeout
	{
		get;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero, nameof(ConfigReadTimeout));
			field = value;
		}
	} = TimeSpan.FromSeconds(15);

	/// <summary>Gets the most characters of device output the session buffers while it waits for the end of a read.</summary>
	/// <value>A positive number of characters. Defaults to 16,777,216 (16 Mi characters); see <see cref="NetTillerOptions.MaxBufferedOutputLength"/>.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is less than 1.</exception>
	/// <remarks>
	/// A read that collects more fails with a <see cref="DeviceOutputLimitExceededException"/>, and the SSH transport applies the same value to text that
	/// piles up unread; <see cref="CommandOptions.MaxBufferedOutputLength"/> overrides the limit of the read loops for one command.
	/// </remarks>
	public int MaxBufferedOutputLength
	{
		get;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxBufferedOutputLength));
			field = value;
		}
	} = NetTillerOptions.DEFAULT_MAX_BUFFERED_OUTPUT_LENGTH;

	/// <summary>Gets the text encoding used by the transport for reads and writes.</summary>
	/// <value>Defaults to UTF-8.</value>
	public Encoding Encoding { get; init; } = Encoding.UTF8;

	/// <summary>Gets the writer that receives the session transcript as plain text.</summary>
	/// <value>A writer, or <see langword="null"/> to have no plain text log. It cannot be combined with <see cref="TranscriptSink"/>.</value>
	/// <remarks>
	/// <para>
	/// Reads are logged after normalization; the login password, the enable secret, the private key and its passphrase are
	/// replaced by <c>********</c> (the values after a secret reference was decoded, as well as literal ones), and so is a
	/// secret that the device printed in pieces. Writes are logged only when
	/// <see cref="TranscriptRecordsWrites"/> is <see langword="true"/>, and the writes of the final logout are logged either way. The writer receives the text and nothing else (no timestamps, no state events); use
	/// <see cref="TranscriptSink"/> for the full record.
	/// </para>
	/// <para>A writer that fails (a closed stream, a full disk) fails the session, as any transcript that cannot be kept does: see <see cref="TranscriptSink"/>.</para>
	/// <para>The log holds the text as the device printed it, so a session that redacts its output (<see cref="NetTillerOptions.RedactCommandOutput"/>) is refused with it.</para>
	/// </remarks>
	public TextWriter? TranscriptWriter { get; init; }

	/// <summary>Gets whether channel writes (commands sent) are recorded in the transcript in addition to reads.</summary>
	/// <value><see langword="false"/> by default. It applies to <see cref="TranscriptWriter"/> and to <see cref="TranscriptSink"/>.</value>
	public bool TranscriptRecordsWrites { get; init; }

	/// <summary>Gets whether the session disposes <see cref="TranscriptWriter"/> when it is disposed.</summary>
	/// <value><see langword="false"/> by default: the caller that supplied the writer owns it.</value>
	public bool DisposeTranscriptWriter { get; init; }

	/// <summary>Gets the sink that receives the transcript of the session as structured entries.</summary>
	/// <value>A sink, or <see langword="null"/> for no transcript. It cannot be combined with <see cref="TranscriptWriter"/>.</value>
	/// <remarks>
	/// <para>
	/// The session opens one transcript at the start and appends every read, the writes when <see cref="TranscriptRecordsWrites"/> is set (and the writes of the final logout either way), the failure of an
	/// operation and the close, with the secrets of the session masked: a sink never sees a credential. The client sets this to the file sink of <see cref="NetTillerOptions.SessionLogDirectory"/>; a caller that opens a
	/// session itself passes its own.
	/// </para>
	/// <para>
	/// A transcript is a record, so a session does not go on without it: when the sink throws, or the file sink reports that its store failed, the session fails with a <see cref="NetTillerException"/> whose message
	/// is fixed text. A sink that prefers to lose entries must catch its own failures.
	/// </para>
	/// <para>The transcript holds the text as the device printed it, so a session that redacts its output (<see cref="NetTillerOptions.RedactCommandOutput"/>) is refused with it.</para>
	/// </remarks>
	public ISessionTranscriptSink? TranscriptSink { get; init; }

	/// <summary>Gets the gate that judges the text the session writes for its caller.</summary>
	/// <value>A gate, or <see langword="null"/> (the default) to ask nothing. The client sets it from the session write gates that were registered (<see cref="GovernanceBuilderExtensions.AddSessionWriteGate{T}"/>), composed into one.</value>
	/// <remarks>
	/// <para>
	/// The gate is asked before the session writes the text of a caller: a command, a configuration line, the configuration-mode command the caller chose, raw text, a commit and a save (see <see cref="ISessionWriteGate"/> for what is asked
	/// and what is not); the client also asks it once about the request of an upload, before it opens a session, which a session that was built by hand never does. It fails closed: whatever the gate throws, or answers nothing, refuses the write with fixed text.
	/// </para>
	/// <para>
	/// <b>A session that was built by hand is governed only if its author sets this member</b>, exactly as for <see cref="TranscriptSink"/>: a session created with <see cref="DeviceSession.CreateAsync"/> over a transport and options
	/// that carry no gate enforces nothing. A session that the client opens always carries the gate of its container.
	/// </para>
	/// </remarks>
	public ISessionWriteGate? WriteGate { get; init; }

	/// <summary>Gets the identifier of the session.</summary>
	/// <value>A GUID, preferably version 7 (<see cref="Guid.CreateVersion7()"/>), or <see langword="null"/> to have the session generate one. The client leaves it unset, so every attempt to connect has an identifier (and a transcript) of its own.</value>
	/// <remarks>The identifier names the transcript of the session. The client puts the identifier of the session it opened on the connect span as <c>goldbull.nettiller.session.id</c>, so a transcript can be matched to a trace.</remarks>
	public Guid? SessionId { get; init; }

	/// <summary>Gets the parser that turns raw command output into structured records.</summary>
	/// <value>A parser, or <see langword="null"/> when structured parsing is not available.</value>
	public ICliOutputParser? OutputParser { get; init; }

	/// <summary>Gets the time source used for every timeout and duration.</summary>
	/// <value>Defaults to <see cref="TimeProvider.System"/>.</value>
	public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

	/// <summary>Gets the logger for session diagnostics.</summary>
	/// <value>A logger, or <see langword="null"/> to disable logging.</value>
	public ILogger? Logger { get; init; }

	/// <summary>Gets the factory used to create the session instruments.</summary>
	/// <value>A meter factory, or <see langword="null"/> to use the shared meter.</value>
	public IMeterFactory? MeterFactory { get; init; }

	/// <summary>Gets the registry that resolves <see cref="DeviceType"/> to a driver.</summary>
	/// <value>The registry that the driver configuration of the host builds. A client sets it on every connection it makes; a <see langword="null"/> registry is refused with a fixed message (<see cref="DeviceUnsupportedException"/>) when a session is opened, because no registry is assumed.</value>
	public DeviceDriverRegistry? DriverRegistry { get; init; }

	/// <summary>Gets the description of the session protocol that opens the connection.</summary>
	/// <value>The descriptor of the active protocol of the credential domain, which the client stamps when it resolves a
	/// call. It is required to open a session: <see langword="null"/> (the default) is refused, and so is a descriptor
	/// whose login style the platform of <see cref="DeviceType"/> does not accept
	/// (<see cref="PlatformDescriptor.AcceptedLogins"/>).</value>
	/// <remarks>
	/// The descriptor decides how the connection is opened and used: where the login takes place (<see cref="TransportDescriptor.Login"/>, which also decides whether the open scans for an expired password), whether a connection without a
	/// shell can be opened (<see cref="TransportDescriptor.SupportsShelllessConnection"/>), and what the credentials must hold. A session cannot be opened without a descriptor, because without one the core would have to guess the protocol; code that opens a session
	/// directly (<see cref="DeviceSession.CreateAsync"/>) sets it.
	/// </remarks>
	public TransportDescriptor? Transport { get; init; }

	/// <summary>Gets a global override of command-echo verification.</summary>
	/// <value><see langword="null"/> (default) lets each call decide; <see langword="true"/> or <see langword="false"/> forces it.</value>
	public bool? VerifyCommandEchoOverride { get; init; }

	/// <summary>Gets a timeout that overrides the read timeout of every read.</summary>
	/// <value>A positive time span, or <see langword="null"/> (or <see cref="TimeSpan.Zero"/>) for no override.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is negative.</exception>
	public TimeSpan? ReadTimeoutOverride
	{
		get;
		init
		{
			if (value is { } timeout)
			{
				ArgumentOutOfRangeException.ThrowIfLessThan(timeout, TimeSpan.Zero, nameof(ReadTimeoutOverride));
			}

			field = value;
		}
	}

	/// <summary>Gets the character sequence the session sends for the Enter key.</summary>
	/// <value>One or two carriage returns or line feeds, or <see langword="null"/> to use the driver default. It wins over every other setting of the Enter sequence.</value>
	/// <exception cref="ArgumentException">Thrown when the value is empty, is longer than two characters, or holds a character other than a carriage return or a line feed (<see cref="EnterSequenceText.RequireCharacters"/>).</exception>
	public string? EnterSequence
	{
		get;
		init => field = value is null ? null : EnterSequenceText.RequireCharacters(value, nameof(EnterSequence));
	}

	/// <summary>Gets the line separator of normalized output.</summary>
	/// <value>A separator that holds a line feed. Defaults to a line feed (<c>\n</c>).</value>
	/// <exception cref="ArgumentNullException">Thrown when the value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the value holds no line feed: the session finds the prompt by the line feed in the normalized text.</exception>
	public string OutputNewLine
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value, nameof(OutputNewLine));
			if (!value.Contains('\n', StringComparison.Ordinal))
			{
				throw new ArgumentException(OUTPUT_NEW_LINE_MESSAGE, nameof(OutputNewLine));
			}

			field = value;
		}
	} = "\n";

	/// <summary>Gets whether the line ends of the device output are normalized to <see cref="OutputNewLine"/>.</summary>
	/// <value><see langword="true"/> by default.</value>
	public bool NormalizeLineEndings { get; init; } = true;

	/// <inheritdoc/>
	public override string ToString() => "DeviceConnectionOptions { redacted }";
}
