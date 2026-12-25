// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Doubles;

/// <summary>The method fields of authentication requests, and the data their signatures cover (RFC 4252).</summary>
internal static class Requests
{
	public const string SERVICE = "ssh-connection";

	public static byte[] Query(TestKey key) => Query(key.Algorithm, key.Blob);

	public static byte[] Query(string algorithm, byte[] blob) =>
		new PeerDataWriter().WriteBoolean(false).WriteString(algorithm).WriteString(blob).ToArray();

	/// <summary>Returns the bytes a <c>publickey</c> signature covers.</summary>
	public static byte[] PublicKeyData(ReadOnlyMemory<byte> sessionId, string user, string service, string algorithm, byte[] blob) =>
		new PeerDataWriter()
			.WriteString(sessionId.Span)
			.WriteByte(SshMessageNumbers.USERAUTH_REQUEST)
			.WriteString(user)
			.WriteString(service)
			.WriteString("publickey")
			.WriteBoolean(true)
			.WriteString(algorithm)
			.WriteString(blob)
			.ToArray();

	public static byte[] PublicKey(string algorithm, byte[] blob, byte[] signature) =>
		new PeerDataWriter().WriteBoolean(true).WriteString(algorithm).WriteString(blob).WriteString(signature).ToArray();

	/// <summary>A <c>publickey</c> request that <paramref name="key"/> has signed for this user and connection.</summary>
	public static byte[] PublicKey(ReadOnlyMemory<byte> sessionId, string user, TestKey key, string service = SERVICE) =>
		PublicKey(key.Algorithm, key.Blob, key.Sign(PublicKeyData(sessionId, user, service, key.Algorithm, key.Blob)));

	public static byte[] Password(string password) => Password(System.Text.Encoding.UTF8.GetBytes(password));

	public static byte[] Password(byte[] password) => new PeerDataWriter().WriteBoolean(false).WriteString(password).ToArray();

	public static byte[] PasswordChange(string oldPassword, string newPassword) =>
		new PeerDataWriter().WriteBoolean(true).WriteString(oldPassword).WriteString(newPassword).ToArray();

	public static byte[] Interactive() => new PeerDataWriter().WriteString(string.Empty).WriteString(string.Empty).ToArray();

	/// <summary>Returns the bytes a <c>hostbased</c> signature covers.</summary>
	public static byte[] HostBasedData(
		ReadOnlyMemory<byte> sessionId,
		string user,
		string service,
		TestKey hostKey,
		string clientHost,
		string clientUser) =>
		new PeerDataWriter()
			.WriteString(sessionId.Span)
			.WriteByte(SshMessageNumbers.USERAUTH_REQUEST)
			.WriteString(user)
			.WriteString(service)
			.WriteString("hostbased")
			.WriteString(hostKey.Algorithm)
			.WriteString(hostKey.Blob)
			.WriteString(clientHost)
			.WriteString(clientUser)
			.ToArray();

	public static byte[] HostBased(string algorithm, byte[] blob, string clientHost, string clientUser, byte[] signature) =>
		new PeerDataWriter()
			.WriteString(algorithm)
			.WriteString(blob)
			.WriteString(clientHost)
			.WriteString(clientUser)
			.WriteString(signature)
			.ToArray();

	/// <summary>A <c>hostbased</c> request that <paramref name="hostKey"/> has signed for this user and connection.</summary>
	public static byte[] HostBased(ReadOnlyMemory<byte> sessionId, string user, TestKey hostKey, string clientHost, string clientUser) =>
		HostBased(
			hostKey.Algorithm,
			hostKey.Blob,
			clientHost,
			clientUser,
			hostKey.Sign(HostBasedData(sessionId, user, SERVICE, hostKey, clientHost, clientUser)));
}
