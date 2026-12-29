// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Negotiation;

/// <summary>
/// The fields of SSH_MSG_KEXINIT.
/// </summary>
/// <remarks>
/// <para>
/// Every list is in preference order. The exchange hash covers the payload as it was sent or received, not a re-encoding
/// of these fields.
/// </para>
/// <para>
/// Specification: RFC 4253 section 7.1.
/// </para>
/// </remarks>
public sealed record SshKeyExchangeInit
{
	private const int COOKIE_LENGTH = 16;

	/// <summary>Gets the random cookie.</summary>
	/// <value>16 bytes.</value>
	public required ReadOnlyMemory<byte> Cookie { get; init; }

	/// <summary>Gets the key exchange methods, and the markers that travel in this list.</summary>
	/// <value>At least one name.</value>
	public required IReadOnlyList<string> KeyExchangeAlgorithms { get; init; }

	/// <summary>Gets the host key algorithms.</summary>
	/// <value>At least one name.</value>
	public required IReadOnlyList<string> ServerHostKeyAlgorithms { get; init; }

	/// <summary>Gets the ciphers from client to server.</summary>
	/// <value>At least one name.</value>
	public required IReadOnlyList<string> EncryptionClientToServer { get; init; }

	/// <summary>Gets the ciphers from server to client.</summary>
	/// <value>At least one name.</value>
	public required IReadOnlyList<string> EncryptionServerToClient { get; init; }

	/// <summary>Gets the MACs from client to server.</summary>
	/// <value>At least one name.</value>
	public required IReadOnlyList<string> MacClientToServer { get; init; }

	/// <summary>Gets the MACs from server to client.</summary>
	/// <value>At least one name.</value>
	public required IReadOnlyList<string> MacServerToClient { get; init; }

	/// <summary>Gets the compression methods from client to server.</summary>
	/// <value>At least one name.</value>
	public required IReadOnlyList<string> CompressionClientToServer { get; init; }

	/// <summary>Gets the compression methods from server to client.</summary>
	/// <value>At least one name.</value>
	public required IReadOnlyList<string> CompressionServerToClient { get; init; }

	/// <summary>Gets the languages from client to server.</summary>
	/// <value>Empty by default; they have no effect.</value>
	// Gap TRN-G14.
	public IReadOnlyList<string> LanguagesClientToServer { get; init; } = [];

	/// <summary>Gets the languages from server to client.</summary>
	/// <value>Empty by default; they have no effect.</value>
	public IReadOnlyList<string> LanguagesServerToClient { get; init; } = [];

	/// <summary>Gets a value indicating whether a guessed key exchange packet follows.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool FirstKexPacketFollows { get; init; }

	/// <summary>Builds the lists of a registry, in its order, with a fresh cookie and no markers.</summary>
	/// <param name="registry">The algorithms to offer.</param>
	/// <param name="random">The source of the cookie.</param>
	/// <returns>The fields.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public static SshKeyExchangeInit Create(ISshRegistry registry, ISshRandom random)
	{
		ArgumentNullException.ThrowIfNull(registry);
		ArgumentNullException.ThrowIfNull(random);
		byte[] cookie = new byte[COOKIE_LENGTH];
		random.Fill(cookie);

		// A cipher that carries its own MAC under the same name is chosen as both or as neither, so it is in both lists.
		IReadOnlyList<string> own = [.. registry.Ciphers.Where(static cipher => cipher.MacMode == SshCipherMacMode.IntegratedSameName).Select(static cipher => cipher.Name)];
		bool preferred = registry.Ciphers.Count > 0 && registry.Ciphers[0].MacMode == SshCipherMacMode.IntegratedSameName;
		IReadOnlyList<string> macs = preferred ? [.. own, .. registry.Macs.Names] : [.. registry.Macs.Names, .. own];

		return new SshKeyExchangeInit
		{
			Cookie = cookie,
			KeyExchangeAlgorithms = [.. registry.KeyExchanges.Names],
			ServerHostKeyAlgorithms = [.. registry.PublicKeyAlgorithms.Names],
			EncryptionClientToServer = [.. registry.Ciphers.Names],
			EncryptionServerToClient = [.. registry.Ciphers.Names],
			MacClientToServer = macs,
			MacServerToClient = macs,
			CompressionClientToServer = [.. registry.Compressions.Names],
			CompressionServerToClient = [.. registry.Compressions.Names],
		};
	}

	/// <summary>Reads the payload of a peer's SSH_MSG_KEXINIT.</summary>
	/// <param name="payload">The payload, message number included.</param>
	/// <returns>The fields.</returns>
	/// <exception cref="SshException">
	/// Thrown with <see cref="SshDisconnectReason.ProtocolError"/> when the payload is malformed, an algorithm list is
	/// empty or bytes follow the reserved field.
	/// </exception>
	public static SshKeyExchangeInit Parse(ReadOnlySpan<byte> payload)
	{
		if (payload.Length < 1 + COOKIE_LENGTH || payload[0] != SshMessageNumbers.KEXINIT)
		{
			throw Malformed("The message is not a key exchange init.");
		}

		SshDataReader reader = new(payload[(1 + COOKIE_LENGTH)..]);
		SshKeyExchangeInit init = new()
		{
			Cookie = payload.Slice(1, COOKIE_LENGTH).ToArray(),
			KeyExchangeAlgorithms = Algorithms(ref reader),
			ServerHostKeyAlgorithms = Algorithms(ref reader),
			EncryptionClientToServer = Algorithms(ref reader),
			EncryptionServerToClient = Algorithms(ref reader),
			MacClientToServer = Algorithms(ref reader),
			MacServerToClient = Algorithms(ref reader),
			CompressionClientToServer = Algorithms(ref reader),
			CompressionServerToClient = Algorithms(ref reader),
			LanguagesClientToServer = reader.ReadNameList(),
			LanguagesServerToClient = reader.ReadNameList(),
			FirstKexPacketFollows = reader.ReadBoolean(),
		};

		// The reserved field is ignored, whatever its value; anything after it is refused.
		_ = reader.ReadUInt32();

		// Gap TRN-G16.
		return reader.Remaining == 0 ? init : throw Malformed("Bytes follow the key exchange init.");
	}

	/// <summary>Builds the payload, message number and reserved field included.</summary>
	/// <returns>The payload.</returns>
	public byte[] ToPayload()
	{
		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = new(output);
		writer.WriteByte(SshMessageNumbers.KEXINIT);
		output.Write(Cookie.Span);
		writer.WriteNameList(KeyExchangeAlgorithms);
		writer.WriteNameList(ServerHostKeyAlgorithms);
		writer.WriteNameList(EncryptionClientToServer);
		writer.WriteNameList(EncryptionServerToClient);
		writer.WriteNameList(MacClientToServer);
		writer.WriteNameList(MacServerToClient);
		writer.WriteNameList(CompressionClientToServer);
		writer.WriteNameList(CompressionServerToClient);
		writer.WriteNameList(LanguagesClientToServer);
		writer.WriteNameList(LanguagesServerToClient);
		writer.WriteBoolean(FirstKexPacketFollows);
		writer.WriteUInt32(0);

		return output.WrittenSpan.ToArray();
	}

	private static SshException Malformed(string message) => new(message) { DisconnectReason = SshDisconnectReason.ProtocolError };

	// Gap TRN-G15.
	private static IReadOnlyList<string> Algorithms(ref SshDataReader reader)
	{
		IReadOnlyList<string> names = reader.ReadNameList();

		return names.Count > 0 ? names : throw Malformed("An algorithm list is empty.");
	}
}
