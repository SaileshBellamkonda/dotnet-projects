// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Negotiation;

/// <summary>
/// The content of SSH_MSG_EXT_INFO.
/// </summary>
/// <remarks>
/// <para>
/// The names and values come from the peer. Unknown names are kept and have no effect; of a repeated name the first value
/// counts.
/// </para>
/// <para>
/// Specification: RFC 8308 sections 2.3, 2.5 and 3.1.
/// </para>
/// </remarks>
public sealed record SshExtensionInfo
{
	internal const string CLIENT_INDICATOR = "ext-info-c";
	internal const string SERVER_INDICATOR = "ext-info-s";
	internal const string SERVER_SIGNATURE_ALGORITHMS = "server-sig-algs";
	internal const string NO_FLOW_CONTROL = "no-flow-control";
	internal const string ELEVATION = "elevation";

	/// <summary>Gets the extensions.</summary>
	/// <value>The value of each name, as bytes.</value>
	public required IReadOnlyDictionary<string, ReadOnlyMemory<byte>> Extensions { get; init; }

	/// <summary>Reads the payload of a peer's SSH_MSG_EXT_INFO.</summary>
	/// <param name="payload">The payload, message number included.</param>
	/// <returns>The extensions.</returns>
	/// <exception cref="SshException">
	/// Thrown with <see cref="SshDisconnectReason.ProtocolError"/> when the payload is malformed; a count the payload
	/// cannot hold is refused before anything is sized from it.
	/// </exception>
	// Gap TRN-G44.
	public static SshExtensionInfo Parse(ReadOnlySpan<byte> payload)
	{
		SshDataReader reader = new(payload);

		if (reader.ReadByte() != SshMessageNumbers.EXT_INFO)
		{
			throw Malformed("Extension information was expected.");
		}

		uint count = reader.ReadUInt32();

		// Each pair takes at least its two lengths, so a larger count cannot be true.
		// Gap TRN-G21.
		if (count > (uint)reader.Remaining / (2 * sizeof(uint)))
		{
			throw Malformed("The extension count is larger than the message.");
		}

		Dictionary<string, ReadOnlyMemory<byte>> extensions = new(StringComparer.Ordinal);

		for (uint index = 0; index < count; index++)
		{
			string name = reader.ReadName();
			extensions.TryAdd(name, reader.ReadString().ToArray());
		}

		return reader.Remaining == 0
			? new SshExtensionInfo { Extensions = extensions }
			: throw Malformed("The extension information has bytes after its last pair.");
	}

	/// <summary>Orders the public key algorithms a client tries.</summary>
	/// <param name="configured">The algorithms of the client's keys, in the client's order; legacy ones only where enabled.</param>
	/// <param name="serverSignatureAlgorithms">
	/// The server's <c>server-sig-algs</c>, or <see langword="null"/> when it sent none.
	/// </param>
	/// <returns>
	/// The configured algorithms: those the server lists first, then the others. Nothing is added and nothing is left
	/// out.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="configured"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<string> OrderSignatureAlgorithms(IReadOnlyList<string> configured, IReadOnlyList<string>? serverSignatureAlgorithms)
	{
		ArgumentNullException.ThrowIfNull(configured);

		if (serverSignatureAlgorithms is null)
		{
			return [.. configured];
		}

		HashSet<string> listed = new(serverSignatureAlgorithms, StringComparer.Ordinal);

		return [.. configured.OrderBy(name => listed.Contains(name) ? 0 : 1)];
	}

	/// <summary>Builds the payload, message number included.</summary>
	/// <returns>The payload.</returns>
	public byte[] ToPayload()
	{
		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = new(output);
		writer.WriteByte(SshMessageNumbers.EXT_INFO);
		writer.WriteUInt32((uint)Extensions.Count);

		foreach ((string name, ReadOnlyMemory<byte> value) in Extensions)
		{
			writer.WriteString(name);
			writer.WriteString(value.Span);
		}

		return output.WrittenSpan.ToArray();
	}

	/// <summary>Reads <c>server-sig-algs</c>.</summary>
	/// <returns>The public key algorithms the server says it accepts, or <see langword="null"/> when it says nothing.</returns>
	public IReadOnlyList<string>? ReadServerSignatureAlgorithms() =>
		Extensions.TryGetValue(SERVER_SIGNATURE_ALGORITHMS, out ReadOnlyMemory<byte> value)
			? Encoding.ASCII.GetString(value.Span).Split(',', StringSplitOptions.RemoveEmptyEntries)
			: null;

	/// <summary>The name that asks for extension information in the first KEXINIT, for one side.</summary>
	internal static string Indicator(bool isServer) => isServer ? SERVER_INDICATOR : CLIENT_INDICATOR;

	/// <summary>Tells whether a name of the key exchange list is an indicator and never a method.</summary>
	internal static bool IsIndicator(string name) => name is CLIENT_INDICATOR or SERVER_INDICATOR;

	private static SshException Malformed(string message) => new(message) { DisconnectReason = SshDisconnectReason.ProtocolError };
}
