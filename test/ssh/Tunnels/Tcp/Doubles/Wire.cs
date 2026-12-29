// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Tunnels.Tcp.Doubles;

/// <summary>
/// The requests and channel opens of RFC 4254 section 7, written without the library's codec.
/// </summary>
internal static class Wire
{
	public const string ORIGINATOR = "192.0.2.1";
	public const int ORIGINATOR_PORT = 50000;

	public static SshRequest Listen(string address, int port) => new("tcpip-forward", Place(address, port), WantReply: true);

	public static SshRequest Cancel(string address, int port) => new("cancel-tcpip-forward", Place(address, port), WantReply: true);

	/// <summary>Writes the data of <c>direct-tcpip</c> and <c>forwarded-tcpip</c>, which have the same layout.</summary>
	public static SshChannelOptions Open(string host, int port) => new()
	{
		Data = new PeerDataWriter()
			.WriteString(host)
			.WriteUInt32((uint)port)
			.WriteString(ORIGINATOR)
			.WriteUInt32(ORIGINATOR_PORT)
			.ToArray(),
	};

	public static SshForwardingOpen ReadOpen(ReadOnlyMemory<byte> data)
	{
		PeerDataReader reader = new(data);
		SshForwardingEndpoint target = new(reader.ReadText(), (int)reader.ReadUInt32());
		SshForwardingEndpoint originator = new(reader.ReadText(), (int)reader.ReadUInt32());

		return new SshForwardingOpen(target, originator);
	}

	private static byte[] Place(string address, int port) => new PeerDataWriter().WriteString(address).WriteUInt32((uint)port).ToArray();
}
