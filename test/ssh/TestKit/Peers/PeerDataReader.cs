// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Text;

namespace GoldBull.Ssh.TestKit.Peers;

/// <summary>
/// Reads the payloads the scripted peer receives, as SSH data types.
/// </summary>
/// <param name="data">The payload.</param>
/// <remarks>
/// <para>
/// A field that goes beyond the data throws <see cref="InvalidDataException"/>, which fails the test.
/// </para>
/// <para>
/// Specification: RFC 4251 section 5.
/// </para>
/// </remarks>
public sealed class PeerDataReader(ReadOnlyMemory<byte> data)
{
	private ReadOnlyMemory<byte> _remaining = data;

	/// <summary>Gets the number of bytes not read yet.</summary>
	/// <value>Zero at the end of the payload.</value>
	public int Remaining => _remaining.Length;

	/// <summary>Reads a byte.</summary>
	/// <returns>The byte.</returns>
	/// <exception cref="InvalidDataException">Thrown when the data ends first.</exception>
	public byte ReadByte() => Take(1).Span[0];

	/// <summary>Reads a boolean.</summary>
	/// <returns><see langword="false"/> for zero, otherwise <see langword="true"/>.</returns>
	/// <exception cref="InvalidDataException">Thrown when the data ends first.</exception>
	public bool ReadBoolean() => ReadByte() != 0;

	/// <summary>Reads a uint32.</summary>
	/// <returns>The value.</returns>
	/// <exception cref="InvalidDataException">Thrown when the data ends first.</exception>
	public uint ReadUInt32() => BinaryPrimitives.ReadUInt32BigEndian(Take(sizeof(uint)).Span);

	/// <summary>Reads a uint64.</summary>
	/// <returns>The value.</returns>
	/// <exception cref="InvalidDataException">Thrown when the data ends first.</exception>
	public ulong ReadUInt64() => BinaryPrimitives.ReadUInt64BigEndian(Take(sizeof(ulong)).Span);

	/// <summary>Reads a string of arbitrary bytes.</summary>
	/// <returns>The bytes.</returns>
	/// <exception cref="InvalidDataException">Thrown when the data ends first.</exception>
	public ReadOnlyMemory<byte> ReadString() => Take(ReadUInt32());

	/// <summary>Reads a string that holds text, in UTF-8.</summary>
	/// <returns>The text.</returns>
	/// <exception cref="InvalidDataException">Thrown when the data ends first.</exception>
	public string ReadText() => Encoding.UTF8.GetString(ReadString().Span);

	/// <summary>Reads a name-list.</summary>
	/// <returns>The names in order; none for an empty list.</returns>
	/// <exception cref="InvalidDataException">Thrown when the data ends first.</exception>
	public string[] ReadNameList()
	{
		string list = ReadText();

		return list.Length == 0 ? [] : list.Split(',');
	}

	private ReadOnlyMemory<byte> Take(uint count)
	{
		if (count > (uint)_remaining.Length)
		{
			throw new InvalidDataException($"A field of {count} bytes goes beyond the {_remaining.Length} bytes left.");
		}

		ReadOnlyMemory<byte> taken = _remaining[..(int)count];
		_remaining = _remaining[(int)count..];

		return taken;
	}
}
