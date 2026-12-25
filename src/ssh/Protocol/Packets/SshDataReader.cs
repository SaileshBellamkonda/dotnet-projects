// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace GoldBull.Ssh.Protocol.Packets;

/// <summary>
/// Reads the SSH data types from a payload or a blob that came from a peer.
/// </summary>
/// <remarks>
/// <para>
/// The data is untrusted. A field that goes beyond the data, a length the data cannot hold and an encoding the
/// specification forbids throw <see cref="SshException"/> with <see cref="SshDisconnectReason.ProtocolError"/>, before
/// anything of the declared size is allocated.
/// </para>
/// <para>
/// Specification: RFC 4251 sections 5 and 6.
/// </para>
/// </remarks>
public ref struct SshDataReader
{
	private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	private readonly ReadOnlySpan<byte> _data;
	private int _position;

	/// <summary>Initializes a new instance of the <see cref="SshDataReader"/> struct.</summary>
	/// <param name="data">The bytes to read; they are not copied.</param>
	public SshDataReader(ReadOnlySpan<byte> data)
	{
		_data = data;
		_position = 0;
	}

	/// <summary>Gets the number of bytes not read yet.</summary>
	/// <value>Zero at the end of the data.</value>
	public readonly int Remaining => _data.Length - _position;

	/// <summary>Reads a byte.</summary>
	/// <returns>The byte.</returns>
	/// <exception cref="SshException">Thrown when the data ends first.</exception>
	public byte ReadByte() => Take(sizeof(byte))[0];

	/// <summary>Reads a boolean.</summary>
	/// <returns><see langword="false"/> for zero, otherwise <see langword="true"/>.</returns>
	/// <exception cref="SshException">Thrown when the data ends first.</exception>
	public bool ReadBoolean() => ReadByte() != 0;

	/// <summary>Reads a uint32.</summary>
	/// <returns>The value.</returns>
	/// <exception cref="SshException">Thrown when the data ends first.</exception>
	public uint ReadUInt32() => BinaryPrimitives.ReadUInt32BigEndian(Take(sizeof(uint)));

	/// <summary>Reads a uint64.</summary>
	/// <returns>The value.</returns>
	/// <exception cref="SshException">Thrown when the data ends first.</exception>
	public ulong ReadUInt64() => BinaryPrimitives.ReadUInt64BigEndian(Take(sizeof(ulong)));

	/// <summary>Reads a string of arbitrary bytes.</summary>
	/// <returns>The bytes, a slice of the data.</returns>
	/// <exception cref="SshException">Thrown when the length goes beyond the data.</exception>
	public ReadOnlySpan<byte> ReadString()
	{
		uint length = ReadUInt32();

		// Compared as unsigned before anything is done with it: the length comes from the peer.
		if (length > (uint)Remaining)
		{
			throw Malformed("A string goes beyond the data.");
		}

		return Take((int)length);
	}

	/// <summary>Reads a string that holds text, in UTF-8.</summary>
	/// <returns>The text.</returns>
	/// <exception cref="SshException">Thrown when the length goes beyond the data.</exception>
	public string ReadText()
	{
		ReadOnlySpan<byte> bytes = ReadString();

		try
		{
			return StrictUtf8.GetString(bytes);
		}
		catch (DecoderFallbackException exception)
		{
			throw new SshException("A text field is not UTF-8.", exception) { DisconnectReason = SshDisconnectReason.ProtocolError };
		}
	}

	/// <summary>Reads a string that holds one name, such as a method or service name.</summary>
	/// <returns>The name.</returns>
	/// <exception cref="SshException">Thrown when the name is not US-ASCII or the length goes beyond the data.</exception>
	public string ReadName()
	{
		return Name(ReadString());
	}

	/// <summary>Reads a name-list.</summary>
	/// <returns>The names in order; none for an empty list.</returns>
	/// <exception cref="SshException">
	/// Thrown when a name is empty or holds a byte a name cannot hold, or the length goes beyond the data.
	/// </exception>
	public IReadOnlyList<string> ReadNameList()
	{
		ReadOnlySpan<byte> list = ReadString();

		if (list.IsEmpty)
		{
			return [];
		}

		List<string> names = [];

		foreach (Range range in list.Split((byte)','))
		{
			names.Add(Name(list[range]));
		}

		return names;
	}

	/// <summary>Reads an mpint.</summary>
	/// <returns>The value.</returns>
	/// <exception cref="SshException">Thrown when the encoding has a redundant leading byte or goes beyond the data.</exception>
	public BigInteger ReadMpint()
	{
		ReadOnlySpan<byte> bytes = ReadString();

		if (bytes.IsEmpty)
		{
			return BigInteger.Zero;
		}

		// A leading 0x00 is needed only before a set top bit, a leading 0xFF only before a clear one; zero is empty.
		bool redundant = bytes[0] switch
		{
			0x00 => bytes.Length == 1 || (bytes[1] & 0x80) == 0,
			0xFF => bytes.Length > 1 && (bytes[1] & 0x80) != 0,
			_ => false,
		};

		return redundant
			// Gap TRN-G27.
			? throw Malformed("An mpint has a redundant leading byte.")
			: new BigInteger(bytes, isUnsigned: false, isBigEndian: true);
	}

	// Gap TRN-G43.
	private static SshException Malformed(string message) => new(message) { DisconnectReason = SshDisconnectReason.ProtocolError };

	/// <summary>A name is printable US-ASCII without a comma or a space.</summary>
	private static string Name(ReadOnlySpan<byte> bytes)
	{
		if (bytes.IsEmpty || bytes.ContainsAnyExceptInRange((byte)0x21, (byte)0x7E) || bytes.Contains((byte)','))
		{
			throw Malformed("A name is empty or holds a character that a name cannot hold.");
		}

		return Encoding.ASCII.GetString(bytes);
	}

	private ReadOnlySpan<byte> Take(int count)
	{
		if (count > Remaining)
		{
			throw Malformed("The data ends too early.");
		}

		ReadOnlySpan<byte> taken = _data.Slice(_position, count);
		_position += count;

		return taken;
	}
}
