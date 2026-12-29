// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Protocol.KeyExchange;
using GoldBull.Ssh.Protocol.Negotiation;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>What the server side of a transport is set up with.</summary>
/// <remarks>Specification: RFC 4253 sections 4 to 11.</remarks>
public sealed class SshServerTransportOptions : SshTransportOptions
{
	/// <summary>Gets or sets the signers of the host keys.</summary>
	/// <value>
	/// Required. At least one, unless a registered key exchange method proves the server itself and needs no host key: a
	/// server without one offers the <c>null</c> host key algorithm alone (RFC 4462 section 5).
	/// </value>
	public required IReadOnlyList<ISshSigner> HostKeys { get; set; }

	/// <summary>Gets or sets what holds the host keys and runs the server side of each key exchange.</summary>
	/// <value>
	/// <see langword="null"/>, the default, for one made from these options. One instance serves one connection; with one
	/// set, <see cref="HostKeys"/> is not used and can be empty.
	/// </value>
	public ISshServerKeyExchangeAuthority? KeyExchangeAuthority { get; set; }

	/// <summary>Gets or sets the services the server provides.</summary>
	/// <value><c>ssh-userauth</c> by default.</value>
	public IReadOnlyList<string> Services { get; set; } = ["ssh-userauth"];

	/// <summary>Gets or sets what decides whether a provided service is permitted on this connection.</summary>
	/// <value><see langword="null"/> permits every provided service.</value>
	public Func<string, bool>? ServicePolicy { get; set; }

	/// <summary>Gets or sets lines sent before the identification.</summary>
	/// <value>None by default. A line cannot start with <c>SSH-</c>.</value>
	public IReadOnlyList<string> PreIdentificationLines { get; set; } = [];

	// Under a profile a host key has to be one that the profile's key types accept, not only of an allowed name.
	internal bool Signs(ISshSigner signer, string name) =>
		signer.Algorithms.Contains(name)
		&& (Registry.Restriction is null
			|| (Registry.PublicKeyAlgorithms.TryGet(name, out ISshPublicKeyAlgorithm? algorithm)
				&& Registry.KeyTypes.TryGet(algorithm.KeyType, out ISshKeyType? type)
				&& type.IsValidPublicKey(signer.PublicKey.Blob.Span)));

	private protected override void ValidateRole()
	{
		if (HostKeys is null || Services is null || PreIdentificationLines is null
			|| (KeyExchangeAuthority is null && HostKeys.Count == 0 && !Registry.KeyExchanges.Any(SshNegotiator.RunsWithoutHostKey)))
		{
			throw new ArgumentException("A server needs at least one host key, its services and its lines.");
		}

		if (KeyExchangeAuthority is null && HostKeys.Count > 0 && !HostKeys.Any(signer => signer.Algorithms.Any(name => Registry.PublicKeyAlgorithms.TryGet(name, out _) && Signs(signer, name))))
		{
			throw new ArgumentException("No host key has an algorithm that the registry holds.");
		}

		if (KeyExchangeAuthority is null)
		{
			foreach (SshRsaKeyExchange method in Registry.KeyExchanges.OfType<SshRsaKeyExchange>())
			{
				method.CheckTransientKeys(HostKeys);
			}
		}

		foreach (string line in PreIdentificationLines)
		{
			// A client reads a line that starts like this as the identification.
			if (line is null || line.StartsWith("SSH-", StringComparison.Ordinal) || line.AsSpan().ContainsAny('\r', '\n', '\0'))
			{
				throw new ArgumentException("A line before the identification is one line that does not start with \"SSH-\".");
			}

			if (Encoding.UTF8.GetByteCount(line) + "\r\n".Length > Limits.MaximumIdentificationLineLength)
			{
				throw new ArgumentException("A line before the identification is too long.");
			}
		}
	}
}
