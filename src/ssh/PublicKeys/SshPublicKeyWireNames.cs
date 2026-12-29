// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// The names of the packets and attributes of the public key subsystem.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4819 sections 3 and 4; RFC 7076 sections 4 and 5.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Constants of this repository are upper case.")]
internal static class SshPublicKeyWireNames
{
	public const string VERSION = "version";
	public const string STATUS = "status";
	public const string ADD = "add";
	public const string REMOVE = "remove";
	public const string LIST = "list";
	public const string LIST_ATTRIBUTES = "listattributes";
	public const string PUBLIC_KEY = "publickey";
	public const string ATTRIBUTE = "attribute";
	public const string ADD_CERTIFICATE = "add-certificate";
	public const string REMOVE_CERTIFICATE = "remove-certificate";
	public const string LIST_CERTIFICATES = "list-certificates";
	public const string LIST_NAMESPACES = "list-namespaces";
	public const string CERTIFICATE = "certificate";
	public const string NAMESPACE = "namespace";
	public const string COMMENT = "comment";
	public const string COMMENT_LANGUAGE = "comment-language";

	/// <summary>Gets the attributes that refuse something, all of its kind when their value is empty.</summary>
	public static FrozenSet<string> Refusals { get; } = FrozenSet.ToFrozenSet(
		["command-override", "subsystem", "x11", "shell", "exec", "agent", "env", "port-forward", "reverse-forward"],
		StringComparer.Ordinal);
}
