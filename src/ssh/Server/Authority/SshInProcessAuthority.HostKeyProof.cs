// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Ssh.Protocol.Packets;

#pragma warning disable GBSSH007 // The proof serves the experimental rotation hook.

namespace GoldBull.Ssh.Server.Authority;

// The proof of host keys: only for keys of this connection, over data built here from its own session identifier.
// Specification: draft-ietf-sshm-hostkey-update-02 sections 2.2, 2.2.1 and 2.2.2.
internal sealed partial class SshInProcessAuthority
{
	private const string PROOF = "hostkeys-prove-0";
	private const string VENDOR_PROOF = "hostkeys-prove-00@openssh.com";
	private const string RSA_KEY_TYPE = "ssh-rsa";
	private const string RSA_SHA256 = "rsa-sha2-256";
	private const string RSA_SHA512 = "rsa-sha2-512";
	private const string CERTIFICATE_MARK = "-cert-";

	/// <inheritdoc />
	public async ValueTask<IReadOnlyList<ReadOnlyMemory<byte>>?> ProveAsync(
		SshHostKeyProofForm form,
		IReadOnlyList<ReadOnlyMemory<byte>> keys,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(keys);

		if (State != SshAuthorityState.LoggedIn || _exchange.Algorithms is not { } algorithms || keys.Count == 0)
		{
			return null;
		}

		List<(ISshSigner Signer, string Algorithm)> chosen = [];

		// Nothing is signed before every key is known to be one of this server, named once.
		foreach (ReadOnlyMemory<byte> blob in keys)
		{
			ISshSigner? signer = _hostKeys.FirstOrDefault(key => IsPlain(key.PublicKey.KeyType) && key.PublicKey.Blob.Span.SequenceEqual(blob.Span));

			if (signer is null
				|| chosen.Exists(taken => taken.Signer.PublicKey.Blob.Span.SequenceEqual(blob.Span))
				|| ProofAlgorithm(signer, algorithms.HostKey) is not { } algorithm)
			{
				return null;
			}

			chosen.Add((signer, algorithm));
		}

		List<ReadOnlyMemory<byte>> signatures = [];

		foreach ((ISshSigner signer, string algorithm) in chosen)
		{
			byte[] data = ProofData(form, signer.PublicKey.Blob.Span);
			signatures.Add(await signer.SignAsync(algorithm, data, cancellationToken).ConfigureAwait(false));
		}

		return signatures;
	}

	// A certificate is not learned this way: what vouches for it is its authority.
	private static bool IsPlain(string keyType) =>
		!keyType.Contains(CERTIFICATE_MARK, StringComparison.Ordinal) && !keyType.StartsWith("x509v3-", StringComparison.Ordinal);

	// RSA keys never sign with SHA-1, so after such a key exchange there is no proof for them; otherwise the hash follows
	// that of the exchange.
	// Gap EXP-G23.
	private static string? ProofAlgorithm(ISshSigner signer, string negotiated)
	{
		string type = signer.PublicKey.KeyType;

		if (type != RSA_KEY_TYPE)
		{
			return signer.Algorithms.Contains(type, StringComparer.Ordinal) ? type : null;
		}

		// The certificate name of an algorithm signs as the algorithm itself does.
		int certificate = negotiated.IndexOf(CERTIFICATE_MARK, StringComparison.Ordinal);
		string agreed = certificate < 0 ? negotiated : negotiated[..certificate];
		IReadOnlyList<string> allowed = agreed switch
		{
			_ when agreed.EndsWith(RSA_KEY_TYPE, StringComparison.Ordinal) => [],
			RSA_SHA256 or "x509v3-rsa2048-sha256" => [RSA_SHA256],
			RSA_SHA512 => [RSA_SHA512],
			_ => [RSA_SHA512, RSA_SHA256],
		};

		return allowed.FirstOrDefault(name => signer.Algorithms.Contains(name, StringComparer.Ordinal));
	}

	private byte[] ProofData(SshHostKeyProofForm form, ReadOnlySpan<byte> hostKey)
	{
		ArrayBufferWriter<byte> buffer = new();
		SshDataWriter writer = new(buffer);
		writer.WriteString(form == SshHostKeyProofForm.Vendor ? VENDOR_PROOF : PROOF);
		writer.WriteString(_exchange.SessionId.Span);
		writer.WriteString(hostKey);

		return buffer.WrittenSpan.ToArray();
	}
}
