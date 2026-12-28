// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace GoldBull.Ssh.Server.Separation.FrontEnd;

/// <summary>What a front end sends ahead of the client's bytes: the address it says the client has.</summary>
/// <remarks>
/// <para>
/// The bytes <c>SSHF</c>, a version of 1, the address family (0 for none, 4 or 6), the port in network byte order and the
/// 0, 4 or 16 bytes of the address. A network process reads it; nothing with privilege does.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal static class SshFrontEndHeader
{
	private const byte VERSION = 1;
	private const byte NONE = 0;
	private const byte IPV4 = 4;
	private const byte IPV6 = 6;
	private const int FIXED = 8;

	private static ReadOnlySpan<byte> Magic => "SSHF"u8;

	/// <summary>Writes the header of a client.</summary>
	/// <param name="stream">The stream to the server.</param>
	/// <param name="client">The client, or <see langword="null"/> where the front end knows no IP address.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that represents the operation.</returns>
	public static ValueTask WriteAsync(Stream stream, EndPoint? client, CancellationToken cancellationToken = default)
	{
		IPEndPoint? end = client as IPEndPoint;
		byte[] address = end?.Address.GetAddressBytes() ?? [];
		byte[] header = new byte[FIXED + address.Length];
		Magic.CopyTo(header);
		header[4] = VERSION;
		header[5] = end is null ? NONE : end.AddressFamily == AddressFamily.InterNetwork ? IPV4 : IPV6;
		BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(6), (ushort)(end?.Port ?? 0));
		address.CopyTo(header.AsSpan(FIXED));

		return stream.WriteAsync(header, cancellationToken);
	}

	/// <summary>Reads the header, and not one byte more.</summary>
	/// <param name="stream">The stream from the front end.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the address the front end reports, if any.</returns>
	/// <exception cref="InvalidDataException">Thrown when the bytes are no header.</exception>
	/// <exception cref="EndOfStreamException">Thrown when the stream ends first.</exception>
	public static async ValueTask<IPEndPoint?> ReadAsync(Stream stream, CancellationToken cancellationToken = default)
	{
		byte[] header = new byte[FIXED];
		await stream.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);

		int length = header[5] switch { NONE => 0, IPV4 => 4, IPV6 => 16, _ => -1 };

		if (!header.AsSpan(0, 4).SequenceEqual(Magic) || header[4] != VERSION || length < 0)
		{
			throw new InvalidDataException("The front end sent no header this server knows.");
		}

		if (length == 0)
		{
			return null;
		}

		byte[] address = new byte[length];
		await stream.ReadExactlyAsync(address, cancellationToken).ConfigureAwait(false);

		return new IPEndPoint(new IPAddress(address), BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(6)));
	}
}
