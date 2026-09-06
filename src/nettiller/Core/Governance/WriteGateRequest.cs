// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// What an <see cref="ISessionWriteGate"/> is asked about: the writes that a session is about to make for its caller, and the operation they belong to.
/// </summary>
/// <remarks>
/// <para>
/// A request carries one item for each pending write of a single entry of the session: one for a command, for a raw write, for the configuration-mode command or for a commit; <b>the whole list</b> for the check that a
/// configuration send makes before it writes its first line (the configuration-mode command the caller chose, every line, the commit when the send commits, the save when it saves), in the order the session would write them;
/// and one line again when the send asks about each line as it writes it, as the last guard. A gate that decides per item decides the same in each case. The request of an upload is one item
/// (<see cref="WriteKind.FileTransfer"/>) that the client asks about before it opens a session, and its <see cref="Operation"/> is always set. The item of a commit (<see cref="WriteKind.Commit"/>) holds the comment as its text and,
/// when the commit asks for more than a comment (a label, a replacement, a trial that the device rolls back unless it is confirmed, a partial commit), the rest in <see cref="GatedWrite.Commit"/>; the commit of a configuration send is
/// the comment alone.
/// </para>
/// <para>
/// <see cref="Operation"/> is the context of the client call the session is serving, as the command policies see it (<see cref="PolicyContext"/>): the device, the credential domain and the actor. It is <see langword="null"/> when no
/// client call is running on the session, as for a session that was built by hand; <see cref="DeviceType"/> is set in every case, so a gate that only needs the platform never depends on the operation. A gate must not treat a
/// missing operation as a denial or as an approval on its own: it is the rule of the host whether an unattributed write is allowed.
/// </para>
/// <para>
/// The members are init-only and the type is not positional, so a member can be added in a later release without breaking a gate. The type prints nothing but its type name: the texts it holds can carry a secret.
/// </para>
/// </remarks>
/// <seealso cref="ISessionWriteGate"/>
public sealed class WriteGateRequest
{
	/// <summary>Gets the pending writes.</summary>
	/// <value>At least one item, in the order the session writes them. The list is read-only.</value>
	public required IReadOnlyList<GatedWrite> Writes { get; init; }

	/// <summary>Gets the device type of the session.</summary>
	/// <value>The registry key of the platform, for example <c>cisco_ios</c>: the base key, the same for every session protocol the platform is reached over. It is set whether or not <see cref="Operation"/> is.</value>
	public required string DeviceType { get; init; }

	/// <summary>Gets the client call that the session is serving.</summary>
	/// <value>The context of the call (device, host, credential domain, actor), or <see langword="null"/> when no client call is running on the session.</value>
	public PolicyContext? Operation { get; init; }
}
