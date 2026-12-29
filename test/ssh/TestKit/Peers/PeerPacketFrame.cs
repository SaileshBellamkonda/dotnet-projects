// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace GoldBull.Ssh.TestKit.Peers;

/// <summary>
/// A binary packet as the scripted peer sends it, valid by default and wrong where a test says so.
/// </summary>
/// <remarks>
/// <para>
/// The frame is packet_length, padding_length, payload, random padding and MAC. By default the padding is the smallest of
/// at least four bytes that makes the four fields before the MAC a multiple of eight or of <see cref="BlockSize"/>,
/// whichever is larger. Nothing is encrypted.
/// </para>
/// <para>
/// Specification: RFC 4253 section 6.
/// </para>
/// </remarks>
public sealed record PeerPacketFrame
{
	private const int HEADER_LENGTH = 5;
	private const int MINIMUM_ALIGNMENT = 8;
	private const int MINIMUM_PADDING = 4;

	/// <summary>Gets the payload.</summary>
	/// <value>The message number and its fields; it can be empty.</value>
	public required ReadOnlyMemory<byte> Payload { get; init; }

	/// <summary>Gets the cipher block size the default padding is computed for.</summary>
	/// <value>Eight by default, also for no cipher.</value>
	public int BlockSize { get; init; } = MINIMUM_ALIGNMENT;

	/// <summary>Gets the number of padding bytes put after the payload.</summary>
	/// <value><see langword="null"/> computes a valid number.</value>
	public int? PaddingSize { get; init; }

	/// <summary>Gets the value written into the padding_length field.</summary>
	/// <value><see langword="null"/> writes the number of padding bytes.</value>
	public byte? DeclaredPaddingLength { get; init; }

	/// <summary>Gets the value written into the packet_length field.</summary>
	/// <value><see langword="null"/> writes the length of padding_length, payload and padding.</value>
	public uint? DeclaredPacketLength { get; init; }

	/// <summary>Gets the bytes put after the padding.</summary>
	/// <value>Empty by default.</value>
	public ReadOnlyMemory<byte> Mac { get; init; }

	/// <summary>Builds the bytes of the frame.</summary>
	/// <returns>The frame as it goes on the wire.</returns>
	public byte[] ToArray()
	{
		int padding = PaddingSize ?? ValidPadding();
		byte[] frame = new byte[HEADER_LENGTH + Payload.Length + padding + Mac.Length];

		BinaryPrimitives.WriteUInt32BigEndian(frame, DeclaredPacketLength ?? (uint)(1 + Payload.Length + padding));
		frame[HEADER_LENGTH - 1] = DeclaredPaddingLength ?? (byte)padding;
		Payload.Span.CopyTo(frame.AsSpan(HEADER_LENGTH));
		RandomNumberGenerator.Fill(frame.AsSpan(HEADER_LENGTH + Payload.Length, padding));
		Mac.Span.CopyTo(frame.AsSpan(HEADER_LENGTH + Payload.Length + padding));

		return frame;
	}

	private int ValidPadding()
	{
		int alignment = Math.Max(MINIMUM_ALIGNMENT, BlockSize);
		int padding = alignment - ((HEADER_LENGTH + Payload.Length) % alignment);

		return padding < MINIMUM_PADDING ? padding + alignment : padding;
	}
}
