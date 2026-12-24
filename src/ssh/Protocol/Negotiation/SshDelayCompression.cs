// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

using System.Buffers;

using GoldBull.Ssh.Protocol.Algorithms;
using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Negotiation;

/// <summary>
/// The <c>delay-compression</c> extension, which turns a compression on once authentication has succeeded. It takes
/// effect only when both sides send it.
/// </summary>
/// <remarks>Specification: RFC 8308 section 3.2.</remarks>
public sealed class SshDelayCompression : ISshExtension
{
	internal const string EXTENSION_NAME = "delay-compression";

	// The one registered method with a delayed start of its own; a plugged-in one says so itself.
	private const string DELAYED_ZLIB = "zlib@openssh.com";

	private readonly byte[] _value;

	/// <summary>Initializes a new instance of the <see cref="SshDelayCompression"/> class.</summary>
	/// <param name="clientToServer">The compressions for the direction from the client, the preferred one first.</param>
	/// <param name="serverToClient">The compressions for the direction from the server, the preferred one first.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when a list is empty or names a compression that has a delayed start of its own.
	/// </exception>
	public SshDelayCompression(IReadOnlyList<string> clientToServer, IReadOnlyList<string> serverToClient)
	{
		Check(clientToServer, nameof(clientToServer));
		Check(serverToClient, nameof(serverToClient));
		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = new(output);
		writer.WriteNameList(clientToServer);
		writer.WriteNameList(serverToClient);
		_value = output.WrittenSpan.ToArray();
	}

	/// <inheritdoc />
	public string Name => EXTENSION_NAME;

	/// <inheritdoc />
	public ReadOnlyMemory<byte>? GetValue(SshExtensionContext context) => _value;

	/// <summary>Chooses the compression of each direction from what the two sides sent.</summary>
	/// <param name="client">The value the client sent.</param>
	/// <param name="server">The value the server sent.</param>
	/// <param name="registry">The registry of this side.</param>
	/// <param name="serverOrder">Whether the server's list decides instead of the client's.</param>
	/// <returns>The first name of the deciding list that the other lists too, for each direction.</returns>
	/// <exception cref="SshException">
	/// Thrown with <see cref="SshDisconnectReason.CompressionError"/> when a direction has no common name or a list names
	/// a method with a delayed start, and with <see cref="SshDisconnectReason.ProtocolError"/> when a value is malformed.
	/// </exception>
	internal static (string ClientToServer, string ServerToClient) Negotiate(
		ReadOnlySpan<byte> client,
		ReadOnlySpan<byte> server,
		ISshRegistry registry,
		bool serverOrder = false)
	{
		(IReadOnlyList<string> clientUp, IReadOnlyList<string> clientDown) = Read(client);
		(IReadOnlyList<string> serverUp, IReadOnlyList<string> serverDown) = Read(server);

		return serverOrder
			? (Choose(serverUp, clientUp, registry), Choose(serverDown, clientDown, registry))
			: (Choose(clientUp, serverUp, registry), Choose(clientDown, serverDown, registry));
	}

	private static (IReadOnlyList<string> ClientToServer, IReadOnlyList<string> ServerToClient) Read(ReadOnlySpan<byte> value)
	{
		SshDataReader reader = new(value);
		IReadOnlyList<string> clientToServer = reader.ReadNameList();
		IReadOnlyList<string> serverToClient = reader.ReadNameList();

		return reader.Remaining == 0
			? (clientToServer, serverToClient)
			: throw new SshException("The delay-compression value has bytes after its lists.") { DisconnectReason = SshDisconnectReason.ProtocolError };
	}

	private static string Choose(IReadOnlyList<string> leading, IReadOnlyList<string> following, ISshRegistry registry)
	{
		foreach (string name in leading.Concat(following))
		{
			if (name == DELAYED_ZLIB || (registry.Compressions.TryGet(name, out ISshCompressionAlgorithm? method) && method.StartsAfterAuthentication))
			{
				throw Failed("The delay-compression lists name a method that has its own delayed start.");
			}
		}

		return leading.FirstOrDefault(name => following.Contains(name) && registry.Compressions.TryGet(name, out _))
			?? throw Failed("The delay-compression lists have no method in common.");
	}

	// Gap TRN-G35.
	private static SshException Failed(string message) => new(message) { DisconnectReason = SshDisconnectReason.CompressionError };

	private static void Check(IReadOnlyList<string> names, string parameterName)
	{
		ArgumentNullException.ThrowIfNull(names, parameterName);

		if (names.Count == 0 || names.Contains(DELAYED_ZLIB))
		{
			throw new ArgumentException("A list names at least one method, and none with a delayed start of its own.", parameterName);
		}
	}

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshDelayCompression other && other._value.AsSpan().SequenceEqual(_value);

	/// <inheritdoc />
	public override int GetHashCode() => _value.Length;
}
