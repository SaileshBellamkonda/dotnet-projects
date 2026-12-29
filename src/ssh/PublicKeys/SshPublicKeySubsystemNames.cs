// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// The names of the public key subsystem.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4819 section 3; RFC 7076 section 3.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshPublicKeySubsystemNames
{
	/// <summary>The subsystem of version 2, which handles public keys.</summary>
	public const string PUBLICKEY = "publickey";

	/// <summary>The subsystem of version 3, which adds certificates and namespaces.</summary>
	public const string PUBLICKEY_P6R = "publickey@p6r.com";

	/// <summary>The namespace of a certificate when none is named.</summary>
	public const string DEFAULT_NAMESPACE = "ssh";
}
