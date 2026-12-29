// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Seeded tests of the framing: what is written is read back under any split of the bytes (RFC 6242 section 4), and no bytes make the reader fail in another way than the documented ones.
/// </summary>
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A fixed seed makes a failure repeatable.")]
public sealed class NetConfFramingPropertyTests
{
	private const int CASES = 500;

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static Func<int> Slices(Random random, int shape) => shape switch
	{
		0 => static () => 1,
		1 => static () => int.MaxValue,
		_ => () => random.Next(1, 20),
	};

	/// <summary>Verifies the round trip of random message lists in both framings.</summary>
	[Fact]
	public async Task EveryMessageList_RoundTripsUnderEverySplit()
	{
		Random random = new(6242);
		const string ALPHABET = "<>/]a# \n\"é";

		for (int round = 0; round < CASES; round++)
		{
			NetConfFraming framing = (NetConfFraming)(round % 2);
			List<string> sent = [];
			using MemoryStream wire = new();
			for (int count = random.Next(1, 6); sent.Count < count;)
			{
				string message = "<" + string.Concat(Enumerable.Range(0, random.Next(0, 60)).Select(_ => ALPHABET[random.Next(ALPHABET.Length)])) + "/";
				if (framing == NetConfFraming.EndOfMessage && (message + "]]>]]>").IndexOf("]]>]]>", StringComparison.Ordinal) != message.Length)
				{
					continue;
				}

				sent.Add(message);
				await NetConfFrameWriter.WriteAsync(wire, Encoding.UTF8.GetBytes(message), framing, Token);
			}

			NetConfFrameReader reader = new(new SlicedStream(wire.ToArray(), Slices(random, random.Next(3))), 4096) { Framing = framing };
			List<string> received = [];
			while (await reader.ReadMessageAsync(Token) is { } next)
			{
				received.Add(Encoding.UTF8.GetString(next));
			}

			Assert.Equal(sent, received);
		}
	}

	/// <summary>Verifies that random bytes end in a message, the end of the stream or a documented failure.</summary>
	[Fact]
	public async Task Garbage_ThrowsOnlyTheDocumentedFailures()
	{
		Random random = new(7589);
		const string ALPHABET = "\n#0123456789]>ax";

		for (int round = 0; round < CASES; round++)
		{
			byte[] garbage = [.. Enumerable.Range(0, random.Next(1, 200)).Select(_ => (byte)ALPHABET[random.Next(ALPHABET.Length)])];
			NetConfFrameReader reader = new(new SlicedStream(garbage, Slices(random, random.Next(3))), 64) { Framing = (NetConfFraming)(round % 2) };

			Exception? failure = await Record.ExceptionAsync(async () =>
			{
				while (await reader.ReadMessageAsync(Token) is { } message)
				{
					Assert.InRange(message.Length, 0, 64);
				}
			});

			Assert.True(failure is null or DeviceProtocolException or DeviceConnectionException or DeviceOutputLimitExceededException, $"Round {round}: {failure?.GetType().Name}");
		}
	}
}
