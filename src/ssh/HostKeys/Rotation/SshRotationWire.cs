// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.HostKeys.Rotation;

// The names of one of the two forms of the requests; a vendor proof signs the vendor name.
// Specification: draft-ietf-sshm-hostkey-update-02 sections 2.2 and 2.2.2.
internal sealed record SshRotationNames(string Advertisement, string Proof, string Signed)
{
	public const string EXTENSION = "hostkeys";

	public static SshRotationNames Standard { get; } = new("hostkeys", "hostkeys-prove", "hostkeys-prove-0");

	public static SshRotationNames Vendor { get; } = new("hostkeys-00@openssh.com", "hostkeys-prove-00@openssh.com", "hostkeys-prove-00@openssh.com");
}

// Specification: draft-ietf-sshm-hostkey-update-02 sections 2.1, 2.2 and 2.2.1.
internal static class SshRotationWire
{
	public const string RSA_KEY_TYPE = "ssh-rsa";

	private const string RSA_SHA256 = "rsa-sha2-256";
	private const string RSA_SHA512 = "rsa-sha2-512";
	private const string CERTIFICATE_MARK = "-cert-";

	public static ReadOnlyMemory<byte> Strings(IEnumerable<ReadOnlyMemory<byte>> values)
	{
		ArrayBufferWriter<byte> buffer = new();
		SshDataWriter writer = new(buffer);

		foreach (ReadOnlyMemory<byte> value in values)
		{
			writer.WriteString(value.Span);
		}

		return buffer.WrittenSpan.ToArray();
	}

	// Stops at the first string over the limit, so that a peer cannot make more be kept than that.
	public static bool TryReadStrings(ReadOnlyMemory<byte> data, int maximum, [NotNullWhen(true)] out List<ReadOnlyMemory<byte>>? values)
	{
		values = [];

		try
		{
			SshDataReader reader = new(data.Span);

			while (reader.Remaining > 0)
			{
				if (values.Count == maximum)
				{
					values = null;

					return false;
				}

				values.Add(reader.ReadString().ToArray());
			}

			return true;
		}
		catch (SshException)
		{
			values = null;

			return false;
		}
	}

	// The name a key or signature blob starts with, or null where it starts with none.
	public static string? NameOf(ReadOnlyMemory<byte> blob)
	{
		try
		{
			SshDataReader reader = new(blob.Span);

			return reader.ReadName();
		}
		catch (SshException)
		{
			return null;
		}
	}

	// A certificate is not learned this way: what vouches for it is its authority.
	public static bool IsPlainKey(string keyType) =>
		!keyType.Contains(CERTIFICATE_MARK, StringComparison.Ordinal) && !keyType.StartsWith("x509v3-", StringComparison.Ordinal);

	// The algorithms an RSA proof may use, which follow the one of the key exchange; none after SHA-1.
	public static IReadOnlyList<string> RsaAlgorithms(string negotiatedHostKey)
	{
		// The certificate name of an algorithm signs as the algorithm itself does.
		int certificate = negotiatedHostKey.IndexOf(CERTIFICATE_MARK, StringComparison.Ordinal);
		string negotiated = certificate < 0 ? negotiatedHostKey : negotiatedHostKey[..certificate];

		if (negotiated.EndsWith(RSA_KEY_TYPE, StringComparison.Ordinal))
		{
			return [];
		}

		if (negotiated is RSA_SHA256 or "x509v3-rsa2048-sha256")
		{
			return [RSA_SHA256];
		}

		// After a key that is not RSA either SHA-2 hash may be used.
		return negotiated == RSA_SHA512 ? [RSA_SHA512] : [RSA_SHA512, RSA_SHA256];
	}

	public static ReadOnlyMemory<byte> SignedData(SshRotationNames names, ReadOnlyMemory<byte> sessionId, ReadOnlyMemory<byte> hostKey)
	{
		ArrayBufferWriter<byte> buffer = new();
		SshDataWriter writer = new(buffer);
		writer.WriteString(names.Signed);
		writer.WriteString(sessionId.Span);
		writer.WriteString(hostKey.Span);

		return buffer.WrittenSpan.ToArray();
	}
}
