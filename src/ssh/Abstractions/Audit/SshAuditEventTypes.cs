// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit;

/// <summary>
/// The kinds of audit event the libraries raise.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
// Gap OPS-G9.
public static class SshAuditEventTypes
{
	/// <summary>A connection was accepted, made or refused.</summary>
	public const string CONNECTION = "connection";

	/// <summary>A key exchange ended.</summary>
	public const string KEY_EXCHANGE = "key-exchange";

	/// <summary>An authentication attempt was answered.</summary>
	public const string AUTHENTICATION = "authentication";

	/// <summary>A channel was opened or refused.</summary>
	public const string CHANNEL = "channel";

	/// <summary>A command or a shell was requested.</summary>
	public const string COMMAND = "command";

	/// <summary>A subsystem was requested.</summary>
	public const string SUBSYSTEM = "subsystem";

	/// <summary>A forwarding was requested.</summary>
	public const string FORWARDING = "forwarding";

	/// <summary>An operation on a file was carried out or refused.</summary>
	public const string FILE_OPERATION = "file-operation";

	/// <summary>A user added or removed a key or certificate of their own, or the change was refused or failed.</summary>
	public const string AUTHORIZED_KEY = "authorized-key";

	/// <summary>A policy decided on a request.</summary>
	public const string POLICY_DECISION = "policy-decision";

	/// <summary>An administration action was carried out or refused.</summary>
	public const string ADMINISTRATION = "administration";

	/// <summary>A connection ended.</summary>
	public const string DISCONNECT = "disconnect";

	/// <summary>A session recording started, was completed, stopped or could not start.</summary>
	public const string RECORDING = "recording";

	/// <summary>A source or an account reached a limit on failed attempts.</summary>
	public const string LOCKOUT = "lockout";

	/// <summary>Audit events were lost; <see cref="SshAuditEvent.Properties"/> says how many.</summary>
	public const string EVENTS_LOST = "events-lost";

	/// <summary>A session whose connection was lost is held for a resume.</summary>
	public const string SESSION_HELD = "session-held";

	/// <summary>A session was attached to a new connection.</summary>
	public const string SESSION_ATTACHED = "session-attached";

	/// <summary>An attach to a session was refused.</summary>
	public const string SESSION_ATTACH_REFUSED = "session-attach-refused";

	/// <summary>A held session ended; <see cref="SshAuditEvent.Action"/> says why.</summary>
	public const string SESSION_ENDED = "session-ended";
}
