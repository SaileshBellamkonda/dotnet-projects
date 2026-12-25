// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Server.Policy.Doubles;

/// <summary>An ECDSA user key whose blob and requests are written here from RFC 4252 and RFC 5656 with .NET alone.</summary>
internal sealed class UserKey : IDisposable
{
	private const string ALGORITHM = "ecdsa-sha2-nistp256";

	private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

	public UserKey()
	{
		ECPoint point = _key.ExportParameters(includePrivateParameters: false).Q;
		Blob = new PeerDataWriter().WriteString(ALGORITHM).WriteString("nistp256").WriteString([4, .. point.X!, .. point.Y!]).ToArray();
	}

	public byte[] Blob { get; }

	public SshPublicKey PublicKey => new() { KeyType = ALGORITHM, Blob = Blob };

	/// <summary>Returns the method fields of a query without signature.</summary>
	public byte[] Query() => new PeerDataWriter().WriteBoolean(false).WriteString(ALGORITHM).WriteString(Blob).ToArray();

	/// <summary>Returns the method fields of a signed request for this user and connection.</summary>
	public byte[] SignedRequest(ReadOnlyMemory<byte> sessionId, string user)
	{
		byte[] data = new PeerDataWriter()
			.WriteString(sessionId.Span)
			.WriteByte(SshMessageNumbers.USERAUTH_REQUEST)
			.WriteString(user)
			.WriteString("ssh-connection")
			.WriteString("publickey")
			.WriteBoolean(true)
			.WriteString(ALGORITHM)
			.WriteString(Blob)
			.ToArray();
		byte[] pair = _key.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
		byte[] inner = new PeerDataWriter()
			.WriteMpint(new BigInteger(pair.AsSpan(0, 32), isUnsigned: true, isBigEndian: true))
			.WriteMpint(new BigInteger(pair.AsSpan(32), isUnsigned: true, isBigEndian: true))
			.ToArray();
		byte[] signature = new PeerDataWriter().WriteString(ALGORITHM).WriteString(inner).ToArray();

		return new PeerDataWriter().WriteBoolean(true).WriteString(ALGORITHM).WriteString(Blob).WriteString(signature).ToArray();
	}

	public void Dispose() => _key.Dispose();
}
