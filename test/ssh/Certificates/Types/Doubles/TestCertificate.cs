// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Certificates.Types.Doubles;

/// <summary>The fields of a certificate, which a test changes before an authority signs them.</summary>
internal sealed record TestCertificate
{
	public required SubjectKey Subject { get; init; }

	/// <summary>Gets the type string, or <see langword="null"/> for the registered name of the subject.</summary>
	public string? Type { get; init; }

	public byte[] Nonce { get; init; } = RandomNumberGenerator.GetBytes(32);

	public ulong Serial { get; init; } = 1;

	public uint Role { get; init; } = 1;

	public string Identifier { get; init; } = "test certificate";

	public string[] Principals { get; init; } = ["alice"];

	public ulong ValidAfter { get; init; }

	public ulong ValidBefore { get; init; } = ulong.MaxValue;

	public (string Name, byte[] Value)[] CriticalOptions { get; init; } = [];

	public (string Name, byte[] Value)[] Extensions { get; init; } = [];

	public byte[] Reserved { get; init; } = [];

	/// <summary>Gets a change to the bytes before they are signed.</summary>
	public Action<byte[]>? BeforeSigning { get; init; }

	public string KeyType => Type ?? Subject.PlainName + "-cert";

	/// <summary>Gets the value of a text option.</summary>
	public static byte[] Text(string value) => new PeerDataWriter().WriteString(value).ToArray();

	/// <summary>Encodes and signs the certificate.</summary>
	public byte[] Issue(SubjectKey authority, string? algorithm = null) =>
		Issue(authority.PublicKey().Blob.ToArray(), data => authority.Sign(algorithm ?? Signing(authority), data));

	/// <summary>Encodes the certificate with any signature key and signature.</summary>
	public byte[] Issue(byte[] signatureKey, Func<byte[], byte[]> sign)
	{
		PeerDataWriter writer = new PeerDataWriter().WriteString(KeyType).WriteString(Nonce);
		Subject.WritePublicFields(writer);
		PeerDataWriter principals = new();

		foreach (string principal in Principals)
		{
			principals.WriteString(principal);
		}

		writer
			.WriteUInt64(Serial)
			.WriteUInt32(Role)
			.WriteString(Identifier)
			.WriteString(principals.ToArray())
			.WriteUInt64(ValidAfter)
			.WriteUInt64(ValidBefore)
			.WriteString(Options(CriticalOptions))
			.WriteString(Options(Extensions))
			.WriteString(Reserved)
			.WriteString(signatureKey);
		byte[] signed = writer.ToArray();
		BeforeSigning?.Invoke(signed);

		return [.. signed, .. new PeerDataWriter().WriteString(sign(signed)).ToArray()];
	}

	private static string Signing(SubjectKey authority) => authority.PlainName == "ssh-rsa" ? "rsa-sha2-512" : authority.PlainName;

	private static byte[] Options((string Name, byte[] Value)[] options)
	{
		PeerDataWriter writer = new();

		foreach ((string name, byte[] value) in options)
		{
			writer.WriteString(name).WriteString(value);
		}

		return writer.ToArray();
	}
}
