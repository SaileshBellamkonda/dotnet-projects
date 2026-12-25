// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>
/// How much one set of keys has been used in one direction, and when it has to be replaced.
/// </summary>
/// <remarks>
/// <para>
/// A rekey is due at the data limit, at 2^31 packets and at the block limit of the cipher: 2^(L/4) blocks for a block of
/// L bits from 128 on, and one gibibyte for a smaller block. One key never covers 2^32 packets. The time limit,
/// <see cref="SshLimits.ReExchangeInterval"/>, is the transport's, on the clock of its options; this class only counts.
/// </para>
/// <para>
/// Specification: RFC 4253 section 9; RFC 4344 sections 3.1 and 3.2; RFC 4251 section 9.3.3.
/// </para>
/// </remarks>
public sealed class SshKeyUsage
{
	// Gaps TRN-G10, TRN-G11.
	private const long PACKETS_BEFORE_REKEY = 1L << 31;
	private const long PACKETS_PER_KEY = 1L << 32;
	// Gap TRN-G12.
	private const long SMALL_BLOCK_BYTES = 1L << 30;

	private readonly long _byteLimit;
	private long _packets;
	private long _bytes;

	/// <summary>Initializes a new instance of the <see cref="SshKeyUsage"/> class for new keys.</summary>
	/// <param name="limits">The bounds, of which the data limit applies here.</param>
	/// <param name="blockSize">The block size of the cipher in bytes.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="limits"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="blockSize"/> is not positive.</exception>
	public SshKeyUsage(SshLimits limits, int blockSize)
	{
		ArgumentNullException.ThrowIfNull(limits);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(blockSize);
		_byteLimit = Math.Min(limits.ReExchangeDataLimit, BlockLimit(blockSize));
	}

	/// <summary>Gets a value indicating whether the keys are due for replacement.</summary>
	/// <value><see langword="true"/> from the first limit reached until <see cref="Reset"/>.</value>
	public bool IsRekeyDue => _packets >= PACKETS_BEFORE_REKEY || _bytes >= _byteLimit;

	/// <summary>Counts packets that used the keys.</summary>
	/// <param name="packets">The number of packets.</param>
	/// <param name="bytes">Their length together.</param>
	/// <exception cref="SshException">
	/// Thrown with <see cref="SshDisconnectReason.KeyExchangeFailed"/> when the key would cover 2^32 packets.
	/// </exception>
	public void Add(long packets, long bytes)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(packets);
		ArgumentOutOfRangeException.ThrowIfNegative(bytes);

		if (packets >= PACKETS_PER_KEY - _packets)
		{
			throw new SshException("One key would cover 2^32 packets.") { DisconnectReason = SshDisconnectReason.KeyExchangeFailed };
		}

		_packets += packets;
		_bytes = bytes > long.MaxValue - _bytes ? long.MaxValue : _bytes + bytes;
	}

	/// <summary>Starts counting again, for new keys.</summary>
	public void Reset()
	{
		_packets = 0;
		_bytes = 0;
	}

	// RFC 4344 section 3.2: 2^(L/4) blocks for a block of L bits from 128 on, and one gibibyte for a smaller block.
	private static long BlockLimit(int blockSize) => blockSize switch
	{
		< 16 => SMALL_BLOCK_BYTES,
		// From 29 bytes on, the blocks of the limit together are more than can be counted.
		< 29 => (1L << (2 * blockSize)) * blockSize,
		_ => long.MaxValue,
	};
}
