// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Doubles;
using GoldBull.Ssh.Protocol.Negotiation;
using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Fuzzing;

// The message parsers and the data types they are made of.
// Specification: RFC 4251 section 5; RFC 4253 sections 7.1, 10 and 11; RFC 8308 section 2.3.
public sealed partial class PacketFuzzTests
{
	// A name of one letter takes two bytes of input and some tens of bytes of memory.
	private const long PARSE_FACTOR = 64;

	[Fact]
	[Trait("Case", "TC-TRANSPORT-004")]
	[Trait("Case", "TC-TRANSPORT-056")]
	public async Task MessageParsers_TakeAnyPayload()
	{
		long accepted = 0;
		long refused = 0;

		int cases = await FuzzRun.CasesAsync(fuzz =>
		{
			Random random = fuzz.Random;
			int kind = random.Next(5);
			byte[] payload = Message(random, kind);

			if (random.Next(5) != 0)
			{
				payload = Mutator.Mutate(random, payload);
			}

			fuzz.Record(payload);
			long before = GC.GetAllocatedBytesForCurrentThread();

			try
			{
				// Mostly the parser of the message; now and then another one, as a wrong message number would do.
				Parse(random.Next(10) == 0 ? random.Next(5) : kind, payload);
				Interlocked.Increment(ref accepted);
			}
			catch (SshException)
			{
				Interlocked.Increment(ref refused);
			}

			Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, (PARSE_FACTOR * payload.Length) + ALLOCATION_ALLOWANCE);

			return Task.CompletedTask;
		}, Budget);

		Assert.True(cases == 1 || (accepted > 0 && refused > 0));
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-004")]
	public async Task DataReader_TakesAnyBytes() =>
		await FuzzRun.CasesAsync(fuzz =>
		{
			Random random = fuzz.Random;
			byte[] data = random.Next(2) == 0 ? Mutator.Bytes(random, random.Next(64)) : Mutator.Mutate(random, Fields(random));
			fuzz.Record(data);
			long before = GC.GetAllocatedBytesForCurrentThread();
			SshDataReader reader = new(data);

			try
			{
				while (reader.Remaining > 0)
				{
					int left = reader.Remaining;
					Read(ref reader, random.Next(9));
					Assert.InRange(reader.Remaining, 0, left - 1);
				}
			}
			catch (SshException)
			{
				// Refused, which is one of the two ways out.
			}

			Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, (PARSE_FACTOR * data.Length) + ALLOCATION_ALLOWANCE);

			return Task.CompletedTask;
		}, Budget);

	private static byte[] Message(Random random, int kind) => kind switch
	{
		0 => new PeerKexInit
		{
			KeyExchange = Names(random),
			HostKey = Names(random),
			CipherClientToServer = Names(random),
			CompressionServerToClient = Names(random),
			FirstKexPacketFollows = random.Next(2) == 0,
		}.ToPayload(),
		1 => new SshExtensionInfo { Extensions = Names(random).Distinct().ToDictionary(static name => name, _ => (ReadOnlyMemory<byte>)Mutator.Bytes(random, random.Next(20))) }.ToPayload(),
		2 => SshTransportMessages.Disconnect(SshDisconnectReason.ByApplication, "bye", "en"),
		3 => SshTransportMessages.ServiceRequest("ssh-userauth"),
		_ => SshTransportMessages.ServiceAccept("ssh-userauth"),
	};

	private static void Parse(int kind, byte[] payload)
	{
		switch (kind)
		{
			case 0:
				SshKeyExchangeInit init = SshKeyExchangeInit.Parse(payload);
				Assert.NotEmpty(init.KeyExchangeAlgorithms);

				break;
			case 1:
				SshExtensionInfo info = SshExtensionInfo.Parse(payload);
				info.ReadServerSignatureAlgorithms();

				break;
			case 2:
				SshTransportMessages.ParseDisconnect(payload);

				break;
			case 3:
				SshTransportMessages.ParseServiceRequest(payload);

				break;
			default:
				SshTransportMessages.ParseServiceAccept(payload);

				break;
		}
	}

	private static List<string> Names(Random random) =>
		[.. Enumerable.Range(0, random.Next(1, random.Next(20) == 0 ? 500 : 5)).Select(index => random.Next(3) == 0 ? "server-sig-algs" : $"n{index}@tests.invalid")];

	private static byte[] Fields(Random random)
	{
		PeerDataWriter writer = new();

		for (int field = random.Next(1, 8); field > 0; field--)
		{
			switch (random.Next(4))
			{
				case 0:
					writer.WriteByte((byte)random.Next(256));

					break;
				case 1:
					writer.WriteUInt32((uint)random.Next());

					break;
				case 2:
					writer.WriteNameList([.. Names(random)]);

					break;
				default:
					writer.WriteString(Mutator.Bytes(random, random.Next(12)));

					break;
			}
		}

		return writer.ToArray();
	}

	private static void Read(ref SshDataReader reader, int field)
	{
		switch (field)
		{
			case 0:
				reader.ReadByte();

				break;
			case 1:
				reader.ReadBoolean();

				break;
			case 2:
				reader.ReadUInt32();

				break;
			case 3:
				reader.ReadUInt64();

				break;
			case 4:
				reader.ReadString();

				break;
			case 5:
				reader.ReadText();

				break;
			case 6:
				reader.ReadName();

				break;
			case 7:
				reader.ReadNameList();

				break;
			default:
				reader.ReadMpint();

				break;
		}
	}
}
