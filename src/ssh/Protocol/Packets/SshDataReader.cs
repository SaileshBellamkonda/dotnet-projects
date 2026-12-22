// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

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
	/// <summary>Initializes a new instance of the <see cref="SshDataReader"/> struct.</summary>
	/// <param name="data">The bytes to read; they are not copied.</param>
	public SshDataReader(ReadOnlySpan<byte> data) => throw new NotImplementedException();

	/// <summary>Gets the number of bytes not read yet.</summary>
	/// <value>Zero at the end of the data.</value>
	public int Remaining { get; }

	/// <summary>Reads a byte.</summary>
	/// <returns>The byte.</returns>
	/// <exception cref="SshException">Thrown when the data ends first.</exception>
	public byte ReadByte() => throw new NotImplementedException();

	/// <summary>Reads a boolean.</summary>
	/// <returns><see langword="false"/> for zero, otherwise <see langword="true"/>.</returns>
	/// <exception cref="SshException">Thrown when the data ends first.</exception>
	public bool ReadBoolean() => throw new NotImplementedException();

	/// <summary>Reads a uint32.</summary>
	/// <returns>The value.</returns>
	/// <exception cref="SshException">Thrown when the data ends first.</exception>
	public uint ReadUInt32() => throw new NotImplementedException();

	/// <summary>Reads a uint64.</summary>
	/// <returns>The value.</returns>
	/// <exception cref="SshException">Thrown when the data ends first.</exception>
	public ulong ReadUInt64() => throw new NotImplementedException();

	/// <summary>Reads a string of arbitrary bytes.</summary>
	/// <returns>The bytes, a slice of the data.</returns>
	/// <exception cref="SshException">Thrown when the length goes beyond the data.</exception>
	public ReadOnlySpan<byte> ReadString() => throw new NotImplementedException();

	/// <summary>Reads a string that holds text, in UTF-8.</summary>
	/// <returns>The text.</returns>
	/// <exception cref="SshException">Thrown when the length goes beyond the data.</exception>
	public string ReadText() => throw new NotImplementedException();

	/// <summary>Reads a string that holds one name, such as a method or service name.</summary>
	/// <returns>The name.</returns>
	/// <exception cref="SshException">Thrown when the name is not US-ASCII or the length goes beyond the data.</exception>
	public string ReadName() => throw new NotImplementedException();

	/// <summary>Reads a name-list.</summary>
	/// <returns>The names in order; none for an empty list.</returns>
	/// <exception cref="SshException">
	/// Thrown when a name is empty or holds a byte a name cannot hold, or the length goes beyond the data.
	/// </exception>
	public IReadOnlyList<string> ReadNameList() => throw new NotImplementedException();

	/// <summary>Reads an mpint.</summary>
	/// <returns>The value.</returns>
	/// <exception cref="SshException">Thrown when the encoding has a redundant leading byte or goes beyond the data.</exception>
	public BigInteger ReadMpint() => throw new NotImplementedException();
}
