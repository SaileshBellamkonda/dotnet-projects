// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Keys;

namespace GoldBull.Ssh.Extensions.Experimental;

/// <summary>
/// Reads public key files of the revised RFC 4716, whose body may hold a certificate.
/// </summary>
/// <remarks>
/// <para>
/// The file format is the one <see cref="SshPublicKeyFile"/> writes; only the body may also be a certificate blob, which
/// the stable reader refuses. Fingerprints stay SHA-256 by default.
/// </para>
/// <para>
/// Specification: draft-josefsson-ssh-rfc4716-00 section 3.4; RFC 4716 section 3.
/// </para>
/// </remarks>
public static class SshRfc4716RevisionFile
{
	/// <summary>Reads a file.</summary>
	/// <param name="text">The file.</param>
	/// <param name="registry">The key types that can be read, the certificate types included.</param>
	/// <returns>The file.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="SshKeyException">Thrown when the file is malformed or its type is not known.</exception>
	public static SshPublicKeyFile Parse(string text, ISshRegistry registry) => throw new NotImplementedException();
}
