// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Certificates.Types;
using GoldBull.Ssh.Keys;

namespace GoldBull.Ssh.Samples;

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

/// <summary>
/// Writes the data types of RFC 4251 section 5.
/// </summary>
internal sealed class WireWriter
{
	private readonly ArrayBufferWriter<byte> _data = new();

	/// <summary>Writes bytes as they are.</summary>
	/// <param name="value">The bytes.</param>
	/// <returns>This writer.</returns>
	public WireWriter Raw(ReadOnlySpan<byte> value)
	{
		_data.Write(value);

		return this;
	}

	/// <summary>Writes a <c>uint32</c>.</summary>
	/// <param name="value">The number.</param>
	/// <returns>This writer.</returns>
	public WireWriter UInt32(uint value)
	{
		Span<byte> bytes = stackalloc byte[sizeof(uint)];
		BinaryPrimitives.WriteUInt32BigEndian(bytes, value);

		return Raw(bytes);
	}

	/// <summary>Writes a <c>uint64</c>.</summary>
	/// <param name="value">The number.</param>
	/// <returns>This writer.</returns>
	public WireWriter UInt64(ulong value)
	{
		Span<byte> bytes = stackalloc byte[sizeof(ulong)];
		BinaryPrimitives.WriteUInt64BigEndian(bytes, value);

		return Raw(bytes);
	}

	/// <summary>Writes a <c>string</c> of bytes: the length and then the bytes.</summary>
	/// <param name="value">The bytes.</param>
	/// <returns>This writer.</returns>
	public WireWriter Bytes(ReadOnlySpan<byte> value) => UInt32((uint)value.Length).Raw(value);

	/// <summary>Writes a <c>string</c> of text.</summary>
	/// <param name="value">The text.</param>
	/// <returns>This writer.</returns>
	public WireWriter Text(string value) => Bytes(Encoding.UTF8.GetBytes(value));

	/// <summary>Writes a positive <c>mpint</c>.</summary>
	/// <param name="value">The magnitude, most significant byte first.</param>
	/// <returns>This writer.</returns>
	public WireWriter Number(ReadOnlySpan<byte> value)
	{
		ReadOnlySpan<byte> digits = value.TrimStart((byte)0);
		bool sign = digits.Length > 0 && digits[0] >= 0x80;
		UInt32((uint)(digits.Length + (sign ? 1 : 0)));

		return (sign ? Raw([0]) : this).Raw(digits);
	}

	/// <summary>Gets what has been written.</summary>
	/// <returns>A copy of the bytes.</returns>
	public byte[] ToArray() => _data.WrittenSpan.ToArray();
}
#pragma warning restore GBSSH005
