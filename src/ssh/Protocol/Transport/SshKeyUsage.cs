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
	/// <summary>Initializes a new instance of the <see cref="SshKeyUsage"/> class for new keys.</summary>
	/// <param name="limits">The bounds, of which the data limit applies here.</param>
	/// <param name="blockSize">The block size of the cipher in bytes.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="limits"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="blockSize"/> is not positive.</exception>
	public SshKeyUsage(SshLimits limits, int blockSize) => throw new NotImplementedException();

	/// <summary>Gets a value indicating whether the keys are due for replacement.</summary>
	/// <value><see langword="true"/> from the first limit reached until <see cref="Reset"/>.</value>
	public bool IsRekeyDue { get; }

	/// <summary>Counts packets that used the keys.</summary>
	/// <param name="packets">The number of packets.</param>
	/// <param name="bytes">Their length together.</param>
	/// <exception cref="SshException">
	/// Thrown with <see cref="SshDisconnectReason.KeyExchangeFailed"/> when the key would cover 2^32 packets.
	/// </exception>
	public void Add(long packets, long bytes) => throw new NotImplementedException();

	/// <summary>Starts counting again, for new keys.</summary>
	public void Reset() => throw new NotImplementedException();
}
