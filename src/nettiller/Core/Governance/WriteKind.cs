// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// What a pending write of a session is, as an <see cref="ISessionWriteGate"/> sees it.
/// </summary>
/// <remarks>
/// <para>
/// The kind is separate from <see cref="DeviceOperationKind"/> on purpose: the batch and configuration steps of the product run as one caller-defined operation (<see cref="DeviceOperationKind.Execute"/>) that counts no command,
/// so the kind of the operation cannot tell a command from a configuration line, and a gate that only lets reads through needs to. Every value names text that a caller handed to the session, the device-changing
/// step that the engine takes for the caller (the commit and the save), or the request of a transfer that changes a file of the device (<see cref="FileTransfer"/>, which the client asks about before it opens a session).
/// </para>
/// <para>
/// The numeric values are fixed: they are part of the contract of a gate that stores or compares them.
/// </para>
/// </remarks>
public enum WriteKind
{
	/// <summary>A command that the caller sent with <see cref="DeviceSession.SendCommandAsync"/>, or the command that the
	/// caller named for
	/// <see cref="DeviceSession.GetConfigAsync(ConfigSource, ConfigRetrievalOptions, CancellationToken)"/>. The text has
	/// the white space at its end removed only while <see cref="CommandOptions.AppendEnter"/> is on, and is verbatim
	/// otherwise.</summary>
	Command = 0,

	/// <summary>A configuration line that the caller passed to <see cref="DeviceSession.SendConfigAsync"/>.</summary>
	ConfigLine = 1,

	/// <summary>The command that the caller chose to enter configuration mode (<see cref="ConfigOptions.ConfigModeCommand"/>, or the argument of <see cref="DeviceSession.EnterConfigModeAsync"/>). The built-in command of the platform is the engine's own text and is never asked about.</summary>
	ConfigModeCommand = 2,

	/// <summary>A commit of the candidate configuration:
	/// <see cref="DeviceSession.CommitAsync(CommitRequest, CancellationToken)"/>, or the commit that a send asks for with
	/// <see cref="ConfigOptions.CommitAfter"/>. The text is the comment of the commit, or empty when there is none; what
	/// the commit asks for beyond its comment (a label, a replacement, a confirm time, a partial scope) is in
	/// <see cref="GatedWrite.Commit"/>.</summary>
	Commit = 3,

	/// <summary>Raw text that the caller passed to <see cref="DeviceSession.WriteAsync"/>, exactly as it will reach the device.</summary>
	Raw = 4,

	/// <summary>A save of the running configuration: the save that a send asks for with <see cref="ConfigOptions.SaveAfter"/>. The text is empty unless the caller named the save command.</summary>
	Save = 5,

	/// <summary>
	/// A transfer of a file to the device that changes its file system: an upload (<see cref="FileTransferDirection.Put"/>), with the move into place of a staged upload and the deletes that clean up an upload that did not complete. The
	/// text is the direction of the transfer, one space, and the path of the file (<c>Put /var/tmp/backup.tgz</c>); it holds no local path and no content. The path is the file system joined to the path within it, as the command set of
	/// the platform joins them, only when the plan of the transfer names a file system: the request names one, or its remote path does (<c>flash:/image.bin</c>), so that a rule on a prefix such as a file system sees it. A request that names
	/// none keeps the remote path as the caller gave it: the default file system of Linux and a file system that the device reports once the connection is open do not count, so such an upload is asked about with the path as it was given.
	/// The text is not canonicalised: <c>..</c> segments, repeated or <c>/./</c> separators and the letter case reach the gate as given. The gate is asked once for the whole request, before the approval hooks are asked and before the
	/// client takes a lease or opens a connection; a call that a filter runs again after a refusal is asked again. A download, and the checks of an upload that only read (the existence, size, digest and free-space checks), are never asked about.
	/// </summary>
	FileTransfer = 6,

	/// <summary>A typed write with no command text of its own: an operation that a management protocol names (<see cref="GatedWrite.Text"/> holds no command line for it).</summary>
	Operation = 7,
}
