// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;

using GoldBull.Ssh.Certificates.Types;
using GoldBull.Ssh.Keys;

namespace GoldBull.Ssh.CertificatesAndSigners;

#pragma warning disable GBSSH005 // Certificates is experimental.

/// <summary>
/// Issues an SSH certificate. The libraries read and judge certificates but issue none, so the sample writes the
/// fields itself.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-sshm-ssh-certificate (certificate format); RFC 4251 section 5 (data types).
/// </para>
/// </remarks>
internal static class CertificateIssuer
{
	/// <summary>Issues a certificate without critical options or extensions.</summary>
	/// <param name="authority">The signer of the authority, an ECDSA key.</param>
	/// <param name="subject">The key that is certified, an ECDSA key on nistp256.</param>
	/// <param name="role">Whether it certifies a user or a host.</param>
	/// <param name="principal">The user name or the host name the certificate is for.</param>
	/// <param name="validBefore">The end of its validity.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the certificate.</returns>
	public static async ValueTask<SshCertificate> IssueAsync(
		ISshSigner authority,
		SshPublicKey subject,
		SshCertificateRole role,
		string principal,
		DateTimeOffset validBefore,
		CancellationToken cancellationToken = default)
	{
		// The public fields of the subject are its key blob without the leading type name.
		ReadOnlyMemory<byte> fields = subject.Blob[(4 + (int)BinaryPrimitives.ReadUInt32BigEndian(subject.Blob.Span))..];
		WireWriter writer = new WireWriter()
			.Text(subject.KeyType + "-cert")
			.Bytes(RandomNumberGenerator.GetBytes(32))
			.Raw(fields.Span)
			.UInt64(1)
			.UInt32((uint)role)
			.Text($"sample {principal}")
			.Bytes(new WireWriter().Text(principal).ToArray())
			.UInt64(0)
			.UInt64((ulong)validBefore.ToUnixTimeSeconds())
			.Bytes([])
			.Bytes([])
			.Bytes([])
			.Bytes(authority.PublicKey.Blob.Span);

		ReadOnlyMemory<byte> signature = await authority.SignAsync(authority.Algorithms[0], writer.ToArray(), cancellationToken).ConfigureAwait(false);

		return SshCertificate.Parse(writer.Bytes(signature.Span).ToArray());
	}
}
#pragma warning restore GBSSH005
