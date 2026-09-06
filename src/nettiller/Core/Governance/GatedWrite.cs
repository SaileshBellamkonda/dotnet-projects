// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// One write that a session is about to make for its caller: what it is and the text it carries.
/// </summary>
/// <remarks>
/// <para>
/// The text is what the session writes, without the line terminator that the engine appends, and it is exactly what the session would write for that kind, so a gate that judges it judges what reaches the device:
/// </para>
/// <list type="bullet">
/// <item>a <see cref="WriteKind.Command"/> has the white space at its end removed while <see cref="CommandOptions.AppendEnter"/> is on (the default), and is verbatim when it is off;</item>
/// <item>a <see cref="WriteKind.ConfigLine"/> and a <see cref="WriteKind.ConfigModeCommand"/> always have the white space at their end removed;</item>
/// <item>a <see cref="WriteKind.Raw"/> write, the comment of a <see cref="WriteKind.Commit"/> and the save command of a <see cref="WriteKind.Save"/> are verbatim;</item>
/// <item>a <see cref="WriteKind.FileTransfer"/> write is the direction of the transfer, one space and the path of the file (<c>Put /var/tmp/backup.tgz</c>): the file system of the request, or the one that its remote path
/// names, joined to the path within it as the command set of the platform joins them, so that a rule on a prefix such as a file system sees it; a request that names no file system, and whose path names none, keeps the remote path as the caller gave it (the default file
/// system of Linux and one that the device reports once connected do not count), and the text is not canonicalised (<c>..</c> segments, <c>//</c> and <c>/./</c> separators and the letter case are as given). The client asks once for the whole request, before the approval hooks
/// are asked: the text holds no local path and no content.</item>
/// </list>
/// <para>
/// The options of a commit are not part of its text: a <see cref="WriteKind.Commit"/> that asks for more than a comment (a label, a replacement of the running configuration, a trial that the device rolls back unless it is confirmed,
/// a partial commit) carries them in <see cref="Commit"/>, which is <see langword="null"/> for a plain commit and for every item of another kind.
/// </para>
/// <para>
/// A gate that matches on the wire bytes cannot do so: the terminator depends on the platform and on the transport, and the engine does not show it to the gate.
/// </para>
/// <para>
/// The text can hold a secret (a configuration line can), so the type prints its kind only: <see cref="ToString"/> never shows the text, and a gate must not log it.
/// </para>
/// <para>
/// A value type, so that a request for a long configuration list allocates one array and no object for each line. The members are set when the value is created: build it with an object initializer.
/// </para>
/// </remarks>
/// <seealso cref="ISessionWriteGate"/>
/// <seealso cref="WriteGateRequest"/>
public readonly record struct GatedWrite
{
	/// <summary>Gets what the write is.</summary>
	/// <value>The kind of the write.</value>
	public required WriteKind Kind { get; init; }

	/// <summary>Gets the text of the write.</summary>
	/// <value>The text as described on <see cref="GatedWrite"/>; empty for a <see cref="WriteKind.Commit"/> without a comment and for a <see cref="WriteKind.Save"/> that names no command. It is never <see langword="null"/>.</value>
	public required string Text { get; init; }

	/// <summary>Gets what the commit asks for beyond its comment.</summary>
	/// <value>The label, the replace flag, the confirm time and the scope of a partial commit, or <see langword="null"/> for a plain commit and for every kind of write but <see cref="WriteKind.Commit"/>.</value>
	public CommitDetail? Commit { get; init; }

	/// <inheritdoc/>
	public override string ToString() => $"GatedWrite {{ {Kind} }}";
}
