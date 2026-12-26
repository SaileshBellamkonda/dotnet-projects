// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Protocol;

namespace GoldBull.Ssh.Server.Separation.Protocol;

/// <summary>Reads or writes the fields of a monitor message, so that one layout serves both.</summary>
/// <remarks>
/// <para>
/// Every method takes the value to write and returns it; when reading, the argument is ignored and the value read is
/// returned. Lengths and counts are compared with their maximum and with what is left before anything is allocated, and
/// both directions refuse the same values. Integers are big-endian.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshMonitorWire
{
	private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	private readonly ArrayBufferWriter<byte>? _output;
	private readonly ReadOnlyMemory<byte> _input;
	private int _position;

	/// <summary>Initializes a new instance that writes.</summary>
	/// <param name="output">Where the fields go.</param>
	public SshMonitorWire(ArrayBufferWriter<byte> output) => _output = output;

	/// <summary>Initializes a new instance that reads.</summary>
	/// <param name="input">The body of one message.</param>
	public SshMonitorWire(ReadOnlyMemory<byte> input) => _input = input;

	/// <summary>Gets how many bytes are not yet read.</summary>
	public int Remaining => _input.Length - _position;

	public byte Byte(byte value)
	{
		if (_output is null)
		{
			return Take(sizeof(byte))[0];
		}

		_output.GetSpan(sizeof(byte))[0] = value;
		_output.Advance(sizeof(byte));

		return value;
	}

	public bool Boolean(bool value)
	{
		byte read = Byte(value ? (byte)1 : (byte)0);

		return read <= 1 ? read == 1 : throw Malformed("A boolean is neither 0 nor 1.");
	}

	public ushort UInt16(ushort value)
	{
		if (_output is null)
		{
			return BinaryPrimitives.ReadUInt16BigEndian(Take(sizeof(ushort)));
		}

		BinaryPrimitives.WriteUInt16BigEndian(_output.GetSpan(sizeof(ushort)), value);
		_output.Advance(sizeof(ushort));

		return value;
	}

	public uint UInt32(uint value)
	{
		if (_output is null)
		{
			return BinaryPrimitives.ReadUInt32BigEndian(Take(sizeof(uint)));
		}

		BinaryPrimitives.WriteUInt32BigEndian(_output.GetSpan(sizeof(uint)), value);
		_output.Advance(sizeof(uint));

		return value;
	}

	public ulong UInt64(ulong value)
	{
		if (_output is null)
		{
			return BinaryPrimitives.ReadUInt64BigEndian(Take(sizeof(ulong)));
		}

		BinaryPrimitives.WriteUInt64BigEndian(_output.GetSpan(sizeof(ulong)), value);
		_output.Advance(sizeof(ulong));

		return value;
	}

	public long Int64(long value) => unchecked((long)UInt64(unchecked((ulong)value)));

	/// <summary>A position or length in a file, which is never negative.</summary>
	public long Offset(long value)
	{
		long read = Int64(value);

		return read >= 0 ? read : throw Malformed("A position or length is negative.");
	}

	/// <summary>An enumeration of one byte; a value without a name is refused.</summary>
	public T Choice<T>(T value)
		where T : struct, Enum
	{
		byte read = Byte((byte)(object)value);
		T choice = (T)Enum.ToObject(typeof(T), read);

		return Enum.IsDefined(choice) ? choice : throw Malformed("A choice has no such value.");
	}

	public byte[] Bytes(byte[] value, int maximum, int minimum = 0)
	{
		if (_output is null)
		{
			return ReadBlock(maximum, minimum).ToArray();
		}

		if (value.Length > maximum || value.Length < minimum)
		{
			throw Malformed("A field is longer or shorter than it may be.");
		}

		_ = UInt32((uint)value.Length);
		_output.Write(value);

		return value;
	}

	/// <summary>UTF-8 text without NUL, of at most <paramref name="maximum"/> bytes.</summary>
	public string Text(string value, int maximum)
	{
		try
		{
			if (_output is null)
			{
				ReadOnlySpan<byte> bytes = ReadBlock(maximum, minimum: 0);

				return bytes.Contains((byte)0) ? throw Malformed("A text holds NUL.") : StrictUtf8.GetString(bytes);
			}

			if (value.Contains('\0', StringComparison.Ordinal) || StrictUtf8.GetByteCount(value) > maximum)
			{
				throw Malformed("A text is too long or holds NUL.");
			}

			_ = Bytes(StrictUtf8.GetBytes(value), maximum);

			return value;
		}
		catch (ArgumentException exception)
		{
			// Both fallback exceptions derive from it: bytes that are not UTF-8 and unpaired surrogates.
			throw new SshException("A text is not UTF-8.", exception) { DisconnectReason = SshDisconnectReason.ProtocolError };
		}
	}

	/// <summary>A name: printable US-ASCII without space, not empty.</summary>
	public string Name(string value, int maximum = SshMonitorMaximum.NAME)
	{
		string name = Text(value, maximum);

		return name.Length > 0 && !name.AsSpan().ContainsAnyExceptInRange('!', '~')
			? name
			: throw Malformed("A name is empty or holds a character that a name cannot hold.");
	}

	public string[] Names(string[] value, int count, int maximum = SshMonitorMaximum.NAME)
	{
		string[] names = Array(value, count);

		for (int index = 0; index < names.Length; index++)
		{
			names[index] = Name(names[index], maximum);
		}

		return names;
	}

	public byte[][] Blobs(byte[][] value, int count, int maximum, int minimum = 0)
	{
		byte[][] blobs = Array(value, count);

		bool done = false;

		try
		{
			for (int index = 0; index < blobs.Length; index++)
			{
				blobs[index] = Bytes(blobs[index], maximum, minimum);
			}

			done = true;
		}
		finally
		{
			// Blobs that were read may be secrets, and no message gets them now.
			if (!done && _output is null)
			{
				foreach (byte[]? blob in blobs)
				{
					CryptographicOperations.ZeroMemory(blob);
				}
			}
		}

		return blobs;
	}

	public T[] Parts<T>(T[] value, int count)
		where T : SshMonitorPart, new()
	{
		T[] parts = Array(value, count);

		for (int index = 0; index < parts.Length; index++)
		{
			parts[index] ??= new T();
			parts[index].Serialize(this);
		}

		return parts;
	}

	public static SshException Malformed(string message) => new(message) { DisconnectReason = SshDisconnectReason.ProtocolError };

	// An item takes at least one byte, so a count beyond what is left is refused before the array is made.
	private T[] Array<T>(T[] value, int count)
	{
		uint length = UInt32((uint)value.Length);

		if (length > (uint)count || (_output is null && length > (uint)Remaining))
		{
			throw Malformed("A list has more items than it may have.");
		}

		return _output is null ? new T[length] : value;
	}

	private ReadOnlySpan<byte> ReadBlock(int maximum, int minimum)
	{
		uint length = UInt32(0);

		if (length > (uint)maximum || length < (uint)minimum || length > (uint)Remaining)
		{
			throw Malformed("A field is longer or shorter than it may be.");
		}

		return Take((int)length);
	}

	private ReadOnlySpan<byte> Take(int count)
	{
		if (count > Remaining)
		{
			throw Malformed("The message ends too early.");
		}

		ReadOnlySpan<byte> taken = _input.Span.Slice(_position, count);
		_position += count;

		return taken;
	}
}
