// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>The SSH_MSG_KEXINIT a scripted peer sends; by default it offers the toy algorithms and no marker.</summary>
internal sealed record PeerKexInit
{
	public IReadOnlyList<string> KeyExchange { get; init; } = [TestRegistry.KEY_EXCHANGE];

	public IReadOnlyList<string> HostKey { get; init; } = [TestRegistry.HOST_KEY];

	public IReadOnlyList<string> CipherClientToServer { get; init; } = [TestRegistry.CIPHER];

	public IReadOnlyList<string> CipherServerToClient { get; init; } = [TestRegistry.CIPHER];

	public IReadOnlyList<string> MacClientToServer { get; init; } = [TestRegistry.MAC];

	public IReadOnlyList<string> MacServerToClient { get; init; } = [TestRegistry.MAC];

	public IReadOnlyList<string> CompressionClientToServer { get; init; } = [TestRegistry.NO_COMPRESSION];

	public IReadOnlyList<string> CompressionServerToClient { get; init; } = [TestRegistry.NO_COMPRESSION];

	public IReadOnlyList<string> LanguagesClientToServer { get; init; } = [];

	public IReadOnlyList<string> LanguagesServerToClient { get; init; } = [];

	public bool FirstKexPacketFollows { get; init; }

	public uint Reserved { get; init; }

	/// <summary>Gets the toy method followed by one more name, such as a marker.</summary>
	public static PeerKexInit With(params string[] extraKeyExchange) => new() { KeyExchange = [TestRegistry.KEY_EXCHANGE, .. extraKeyExchange] };

	public byte[] ToPayload()
	{
		PeerDataWriter writer = new();
		writer.WriteByte(SshMessageNumbers.KEXINIT).WriteRaw(Enumerable.Repeat((byte)0x5a, 16).ToArray());

		foreach (IReadOnlyList<string> list in (IReadOnlyList<string>[])
			[KeyExchange, HostKey, CipherClientToServer, CipherServerToClient, MacClientToServer, MacServerToClient, CompressionClientToServer, CompressionServerToClient, LanguagesClientToServer, LanguagesServerToClient])
		{
			writer.WriteNameList([.. list]);
		}

		return writer.WriteBoolean(FirstKexPacketFollows).WriteUInt32(Reserved).ToArray();
	}
}
