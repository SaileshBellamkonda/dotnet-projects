// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// Seeded property and fuzz tests of the Telnet codec: it parses bytes from an untrusted device, so its result must not depend on how the stream was cut into reads, must agree with an
/// independent reference parser, and must never write more than it was given or throw, whatever the bytes are.
/// </summary>
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "The streams are generated from fixed seeds so that a failure can be reproduced from the seed in its message; nothing depends on the numbers being unpredictable.")]
public sealed class TelnetCodecPropertyTests
{
	private const int BASE_SEED = 20261016;

	private const int STREAMS = 4000;

	private const byte IAC = TelnetCodec.IAC;

	[Fact]
	public void Result_DoesNotDependOnHowTheStreamIsCutIntoReads()
	{
		for (int seed = 0; seed < STREAMS; seed++)
		{
			Random random = new(BASE_SEED + seed);
			byte[] stream = RandomStream(random, 300);
			DecodeResult whole = CodecDriver.Run(stream);
			int[] chunks = [.. Enumerable.Range(0, 1 + random.Next(0, 8)).Select(_ => random.Next(1, 18))];

			DecodeResult cut = CodecDriver.Run(stream, chunks);

			AssertSame(whole, cut, seed, stream);
		}
	}

	[Fact]
	public void Result_AgreesWithAnIndependentReferenceParser()
	{
		for (int seed = 0; seed < STREAMS; seed++)
		{
			Random random = new(BASE_SEED + 100_000 + seed);
			byte[] stream = RandomStream(random, 300);
			(List<byte> expectedOutput, List<(byte Command, byte Option)> expectedReplies) = Reference(stream);

			DecodeResult actual = CodecDriver.Run(stream, random.Next(1, 40));

			Assert.True(expectedOutput.SequenceEqual(actual.Output), $"Output differs for seed {seed}: {Convert.ToHexString(stream)}");
			Assert.True(expectedReplies.SequenceEqual(actual.Replies), $"Replies differ for seed {seed}: {Convert.ToHexString(stream)}");
			Assert.Equal(TelnetViolation.None, actual.Violation);
		}
	}

	[Fact]
	public void Output_NeverHoldsNulXonOrXoff_AndNeverExceedsTheInput()
	{
		for (int seed = 0; seed < STREAMS; seed++)
		{
			Random random = new(BASE_SEED + 200_000 + seed);
			byte[] stream = RandomStream(random, 500);

			DecodeResult result = CodecDriver.Run(stream, random.Next(1, 64));

			Assert.True(result.Output.Length <= stream.Length);
			Assert.DoesNotContain((byte)0x00, result.Output);
			Assert.DoesNotContain((byte)0x11, result.Output);
			Assert.DoesNotContain((byte)0x13, result.Output);
		}
	}

	[Fact]
	public void EveryReply_AnswersARequestTheDeviceMade()
	{
		for (int seed = 0; seed < STREAMS; seed++)
		{
			Random random = new(BASE_SEED + 300_000 + seed);
			byte[] stream = RandomStream(random, 300);

			DecodeResult result = CodecDriver.Run(stream, random.Next(1, 20));

			foreach ((byte command, byte option) in result.Replies)
			{
				byte request = command == TelnetCodec.WONT ? TelnetCodec.DO : TelnetCodec.WILL;
				Assert.True(command is TelnetCodec.WONT or TelnetCodec.DONT, $"Unexpected reply command {command} for seed {seed}.");
				Assert.True(ContainsRequest(stream, request, option), $"Reply {command}/{option} without request {request} for seed {seed}: {Convert.ToHexString(stream)}");
			}
		}
	}

	[Fact]
	public void PureNoise_NeverThrows_AndStaysWithinTheBounds()
	{
		for (int seed = 0; seed < 500; seed++)
		{
			Random random = new(BASE_SEED + 400_000 + seed);
			byte[] noise = new byte[random.Next(0, 20_000)];
			random.NextBytes(noise);
			TelnetCodec codec = new();
			List<(byte Command, byte Option)> replies = [];
			byte[] output = new byte[noise.Length];

			int written = codec.Decode(noise, output, replies);

			Assert.True(written <= noise.Length);
			Assert.True(codec.RepliesSent <= TelnetCodec.MAX_NEGOTIATION_REPLIES);
			Assert.Equal(replies.Count, codec.RepliesSent);
		}
	}

	[Fact]
	public void ReplyBudget_HoldsForAnyStream_HoweverLong()
	{
		Random random = new(BASE_SEED + 500_000);
		TelnetCodec codec = new();
		List<(byte Command, byte Option)> replies = [];
		byte[] chunk = new byte[4096];
		byte[] output = new byte[chunk.Length];
		int total = 0;

		for (int round = 0; round < 400 && codec.Violation == TelnetViolation.None; round++)
		{
			random.NextBytes(chunk);
			for (int i = 0; i + 2 < chunk.Length; i += 3)
			{
				chunk[i] = IAC;
				chunk[i + 1] = random.Next(0, 2) == 0 ? TelnetCodec.DO : TelnetCodec.DONT;
				chunk[i + 2] = (byte)random.Next(0, 4);
			}

			replies.Clear();
			_ = codec.Decode(chunk, output, replies);
			total += replies.Count;
		}

		Assert.Equal(TelnetViolation.TooManyNegotiations, codec.Violation);
		Assert.Equal(TelnetCodec.MAX_NEGOTIATION_REPLIES, total);
	}

	private static void AssertSame(DecodeResult expected, DecodeResult actual, int seed, byte[] stream)
	{
		Assert.True(expected.Output.SequenceEqual(actual.Output), $"Output differs for seed {seed}: {Convert.ToHexString(stream)}");
		Assert.True(expected.Replies.SequenceEqual(actual.Replies), $"Replies differ for seed {seed}: {Convert.ToHexString(stream)}");
		Assert.Equal(expected.Violation, actual.Violation);
	}

	private static byte[] RandomStream(Random random, int maxLength)
	{
		int length = random.Next(0, maxLength + 1);
		byte[] stream = new byte[length];
		byte[] commands = [TelnetCodec.DO, TelnetCodec.DONT, TelnetCodec.WILL, TelnetCodec.WONT, TelnetCodec.SB, TelnetCodec.SE, 241, 249];
		for (int i = 0; i < length; i++)
		{
			int pick = random.Next(0, 100);
			stream[i] = pick switch
			{
				< 22 => IAC,
				< 45 => commands[random.Next(commands.Length)],
				< 60 => (byte)random.Next(0, 5),
				< 66 => (byte)(random.Next(0, 3) == 0 ? 0x11 : 0x13),
				_ => (byte)random.Next(0, 256),
			};
		}

		return stream;
	}

	private static bool ContainsRequest(byte[] stream, byte request, byte option)
	{
		for (int i = 0; i + 2 < stream.Length; i++)
		{
			if (stream[i] == IAC && stream[i + 1] == request && stream[i + 2] == option)
			{
				return true;
			}
		}

		return false;
	}

	// A parser written as straight code over the whole stream (no state machine), to check the state machine against.
	private static (List<byte> Output, List<(byte Command, byte Option)> Replies) Reference(byte[] stream)
	{
		List<byte> output = [];
		List<(byte Command, byte Option)> replies = [];
		bool[] refusedLocal = new bool[256];
		bool[] refusedRemote = new bool[256];
		int i = 0;
		while (i < stream.Length)
		{
			byte b = stream[i];
			if (b != IAC)
			{
				if (b is not (0x00 or 0x11 or 0x13))
				{
					output.Add(b);
				}

				i++;
				continue;
			}

			if (i + 1 >= stream.Length)
			{
				break;
			}

			byte command = stream[i + 1];
			if (command == IAC)
			{
				output.Add(IAC);
				i += 2;
			}
			else if (command is TelnetCodec.DO or TelnetCodec.DONT or TelnetCodec.WILL or TelnetCodec.WONT)
			{
				if (i + 2 >= stream.Length)
				{
					break;
				}

				byte option = stream[i + 2];
				switch (command)
				{
					case TelnetCodec.DO when !refusedLocal[option]:
						replies.Add((TelnetCodec.WONT, option));
						refusedLocal[option] = true;
						break;
					case TelnetCodec.WILL when !refusedRemote[option]:
						replies.Add((TelnetCodec.DONT, option));
						refusedRemote[option] = true;
						break;
					case TelnetCodec.DONT:
						refusedLocal[option] = false;
						break;
					case TelnetCodec.WONT:
						refusedRemote[option] = false;
						break;
				}

				i += 3;
			}
			else if (command == TelnetCodec.SB)
			{
				int j = i + 2;
				bool ended = false;
				while (j < stream.Length)
				{
					if (stream[j] == IAC)
					{
						if (j + 1 >= stream.Length)
						{
							j = stream.Length;
							break;
						}

						if (stream[j + 1] == TelnetCodec.SE)
						{
							j += 2;
							ended = true;
							break;
						}

						j += 2;
					}
					else
					{
						j++;
					}
				}

				i = ended ? j : stream.Length;
			}
			else
			{
				i += 2;
			}
		}

		return (output, replies);
	}
}
