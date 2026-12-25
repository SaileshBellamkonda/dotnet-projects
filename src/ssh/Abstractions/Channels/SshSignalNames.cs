// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Channels;

/// <summary>
/// The signal names of the connection protocol.
/// </summary>
/// <remarks>
/// <para>
/// Other signals take the form <c>name@domain</c>.
/// </para>
/// <para>
/// Specification: RFC 4254 section 6.10.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshSignalNames
{
	/// <summary>Abort.</summary>
	public const string ABORT = "ABRT";

	/// <summary>Alarm.</summary>
	public const string ALARM = "ALRM";

	/// <summary>Floating point exception.</summary>
	public const string FLOATING_POINT = "FPE";

	/// <summary>Hang up.</summary>
	public const string HANG_UP = "HUP";

	/// <summary>Illegal instruction.</summary>
	public const string ILLEGAL_INSTRUCTION = "ILL";

	/// <summary>Interrupt.</summary>
	public const string INTERRUPT = "INT";

	/// <summary>Kill.</summary>
	public const string KILL = "KILL";

	/// <summary>Broken pipe.</summary>
	public const string PIPE = "PIPE";

	/// <summary>Quit.</summary>
	public const string QUIT = "QUIT";

	/// <summary>Segmentation violation.</summary>
	public const string SEGMENTATION_VIOLATION = "SEGV";

	/// <summary>Terminate.</summary>
	public const string TERMINATE = "TERM";

	/// <summary>User signal 1.</summary>
	public const string USER_1 = "USR1";

	/// <summary>User signal 2.</summary>
	public const string USER_2 = "USR2";
}
