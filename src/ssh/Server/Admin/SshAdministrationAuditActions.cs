// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Admin;

/// <summary>
/// The <see cref="SshAuditEvent.Action"/> values of administration events.
/// </summary>
/// <remarks>
/// <para>
/// Each event has the type <see cref="SshAuditEventTypes.ADMINISTRATION"/>, the administrator as its user name and,
/// for an action on one session, the connection identifier as its target.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshAdministrationAuditActions
{
	/// <summary>The sessions were listed.</summary>
	public const string LIST = "list";

	/// <summary>A watch of a session started.</summary>
	public const string WATCH = "watch";

	/// <summary>A watch of a session ended.</summary>
	public const string WATCH_END = "watch-end";

	/// <summary>A session was ended.</summary>
	public const string TERMINATE = "terminate";

	/// <summary>The configuration was reloaded.</summary>
	public const string RELOAD = "reload";

	/// <summary>The server was drained.</summary>
	public const string DRAIN = "drain";
}
