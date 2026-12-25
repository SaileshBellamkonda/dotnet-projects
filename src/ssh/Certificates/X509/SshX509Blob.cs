// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>The public key blob of a certificate key and the chaining of its certificates.</summary>
/// <remarks>Specification: RFC 6187 section 2.1.</remarks>
internal static class SshX509Blob
{
	public static byte[] Write(string format, IReadOnlyList<X509Certificate2> certificates, IReadOnlyList<ReadOnlyMemory<byte>> ocspResponses)
	{
		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = new(output);
		writer.WriteString(format);
		writer.WriteUInt32((uint)certificates.Count);

		foreach (X509Certificate2 certificate in certificates)
		{
			writer.WriteString(certificate.RawData);
		}

		writer.WriteUInt32((uint)ocspResponses.Count);

		foreach (ReadOnlyMemory<byte> response in ocspResponses)
		{
			writer.WriteString(response.Span);
		}

		return output.WrittenSpan.ToArray();
	}

	/// <summary>
	/// Splits a blob into its name, certificates and responses. The counts and lengths are checked before anything is
	/// kept, so a blob cannot make the reader allocate for what it only claims.
	/// </summary>
	/// <exception cref="SshException">Thrown when the blob is malformed or exceeds a limit.</exception>
	public static (string Format, byte[][] Certificates, ReadOnlyMemory<byte>[] OcspResponses) Read(ReadOnlySpan<byte> blob, SshX509Limits limits)
	{
		SshDataReader reader = new(blob);
		string format = reader.ReadName();
		uint count = reader.ReadUInt32();

		if (count == 0 || count > limits.MaximumCertificates)
		{
			throw Malformed("The key carries no certificate or more certificates than the limit.");
		}

		byte[][] certificates = new byte[count][];

		for (int index = 0; index < certificates.Length; index++)
		{
			certificates[index] = Item(ref reader, limits);
		}

		uint responses = reader.ReadUInt32();

		if (responses > count)
		{
			throw Malformed("The key carries more OCSP responses than certificates.");
		}

		ReadOnlyMemory<byte>[] ocsp = new ReadOnlyMemory<byte>[responses];

		for (int index = 0; index < ocsp.Length; index++)
		{
			ocsp[index] = Item(ref reader, limits);
		}

		return reader.Remaining == 0 ? (format, certificates, ocsp) : throw Malformed("The key has bytes left over.");
	}

	/// <summary>Says whether each certificate is followed by the one whose subject it names as its issuer.</summary>
	public static bool IsChain(IReadOnlyList<X509Certificate2> certificates)
	{
		for (int index = 1; index < certificates.Count; index++)
		{
			if (!certificates[index - 1].IssuerName.RawData.AsSpan().SequenceEqual(certificates[index].SubjectName.RawData))
			{
				return false;
			}
		}

		return true;
	}

	public static SshKeyException Malformed(string message, Exception? cause = null) =>
		new(message, cause!) { Failure = SshKeyFailure.Malformed };

	private static byte[] Item(ref SshDataReader reader, SshX509Limits limits)
	{
		ReadOnlySpan<byte> item = reader.ReadString();

		return item.Length <= limits.MaximumCertificateLength ? item.ToArray() : throw Malformed("A certificate or response exceeds the limit.");
	}
}
