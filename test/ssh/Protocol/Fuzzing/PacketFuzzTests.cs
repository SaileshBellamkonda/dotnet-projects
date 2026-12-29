// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Fuzzing;

/// <summary>Random and damaged input for everything that reads what a peer sends.</summary>
/// <remarks>
/// <para>
/// A case passes when the input is accepted or refused with a <see cref="SshException"/>, comes to an end, and costs
/// memory in proportion to what arrived, not to what it claims.
/// </para>
/// <para>Specification: RFC 4251 section 5; RFC 4253 sections 4.2, 6 and 7.1; RFC 8308 section 2.3.</para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A fuzz case has to come out the same from its seed.")]
public sealed partial class PacketFuzzTests
{
	private const int MINIMUM_PADDING = 4;

	// What an exception with its stack trace and the first use of a code path may cost.
	private const long ALLOCATION_ALLOWANCE = 96 * 1024;

	private static readonly TimeSpan Budget = TimeSpan.FromSeconds(1);

	private enum Framing
	{
		Clear,
		CipherAndMac,
		EncryptThenMac,
		AuthenticatingCipher,
		SeparateLength,
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-043")]
	[Trait("Case", "TC-LIMITS-002")]
	public async Task PacketReader_TakesAnyStream()
	{
		long accepted = 0;
		long refused = 0;

		int cases = await FuzzRun.CasesAsync(async fuzz =>
		{
			Random random = fuzz.Random;
			Framing framing = (Framing)random.Next(5);
			FuzzCipher cipher = Cipher(random, framing);
			FuzzMac? mac = framing is Framing.CipherAndMac or Framing.EncryptThenMac
				? new FuzzMac(random.Next(2) == 0 ? 20 : 32, framing == Framing.EncryptThenMac)
				: null;
			byte[] stream = fuzz.Record(Stream(random, framing, cipher, mac));
			SshLimits limits = new() { MaximumPacketLength = random.Next(4) == 0 ? 35000 : 1024 * 1024 };
			SshPacketReader reader = new(new TricklingReader(stream, random), limits);

			if (framing != Framing.Clear)
			{
				reader.Protect(cipher, cipher, mac, mac);
			}

			long before = GC.GetAllocatedBytesForCurrentThread();
			long payloadBytes = 0;

			try
			{
				while (true)
				{
					ValueTask<SshPacket> read = reader.ReadAsync();
					Assert.True(read.IsCompleted, "The whole input is there, so a read does not wait.");
					SshPacket packet = await read;
					Assert.InRange(packet.Payload.Length, 1, stream.Length);
					payloadBytes += packet.Payload.Length;
					Assert.InRange(payloadBytes, 1, stream.Length);
					Interlocked.Increment(ref accepted);
				}
			}
			catch (SshException)
			{
				Interlocked.Increment(ref refused);
			}

			Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, (8L * stream.Length) + ALLOCATION_ALLOWANCE);
		}, Budget);

		// The cases reach both sides of the checks, or they test nothing.
		Assert.True(cases == 1 || (accepted > 0 && refused > 0));
	}

	private static FuzzCipher Cipher(Random random, Framing framing) => new(random)
	{
		BlockSize = random.Next(2) == 0 ? 8 : 16,
		MacMode = framing is Framing.CipherAndMac or Framing.EncryptThenMac ? SshCipherMacMode.Separate : SshCipherMacMode.Integrated,
		TagLength = framing is Framing.AuthenticatingCipher or Framing.SeparateLength ? 16 : 0,
		LengthEncoding = framing switch
		{
			Framing.CipherAndMac => SshPacketLengthEncoding.EncryptedWithPacket,
			Framing.SeparateLength => SshPacketLengthEncoding.EncryptedSeparately,
			_ => SshPacketLengthEncoding.Clear,
		},
		AlignsLengthField = framing is not (Framing.AuthenticatingCipher or Framing.SeparateLength),
		FailureRate = random.Next(4) == 0 ? 4 : 0,
	};

	// Packets that are right for the framing, most of them then damaged, and now and then nothing but noise.
	private static byte[] Stream(Random random, Framing framing, FuzzCipher cipher, FuzzMac? mac)
	{
		if (random.Next(8) == 0)
		{
			return Mutator.Bytes(random, random.Next(200));
		}

		int block = framing == Framing.Clear ? 8 : cipher.BlockSize;
		int unaligned = framing is Framing.EncryptThenMac or Framing.AuthenticatingCipher or Framing.SeparateLength ? sizeof(uint) : 0;
		int tagLength = framing == Framing.Clear ? 0 : mac?.TagLength ?? cipher.TagLength;
		List<byte> stream = [];

		for (int packet = random.Next(1, 4); packet > 0; packet--)
		{
			int payload = random.Next(50) == 0 ? random.Next(30000, 34000) : random.Next(1, 300);
			int unpadded = sizeof(uint) + 1 + payload;
			int padding = block - ((unpadded - unaligned) % block);
			padding += padding < MINIMUM_PADDING ? block : 0;

			while (unpadded + padding < Math.Max(16, block))
			{
				padding += block;
			}

			byte[] frame = new byte[unpadded + padding + tagLength];
			random.NextBytes(frame);
			BinaryPrimitives.WriteUInt32BigEndian(frame, (uint)(unpadded + padding - sizeof(uint)));
			frame[sizeof(uint)] = (byte)padding;
			stream.AddRange(frame);
		}

		return random.Next(3) == 0 ? [.. stream] : Mutator.Mutate(random, [.. stream]);
	}
}
