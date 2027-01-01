// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.Snmp.Loopback;

namespace GoldBull.NetTiller.Protocol.Snmp.Codec;

/// <summary>Malformed and mutated input for the message decoder. Everything comes from fixed vectors and a fixed seed, so that a failure replays.</summary>
public sealed class SnmpDecoderFuzzTests
{
	private const int SEED = 161_803;

	private const int ROUNDS = 10_000;

	// What one decode may allocate: a fixed part, most of it for the exception, and a part for each octet of input.
	private const int FIXED_ALLOCATION = 16 * 1024;

	private const int ALLOCATION_PER_OCTET = 64;

	private static readonly SnmpLimits _limits = new();

	// The length octets 0, 127, 128, 255, 65535, 2^31 - 1 and 2^32 - 1, then the indefinite form, the reserved form and more octets than the limit.
	private static readonly byte[][] _lengthOctets =
	[
		[0x00],
		[0x7F],
		[0x81, 0x80],
		[0x81, 0xFF],
		[0x82, 0xFF, 0xFF],
		[0x84, 0x7F, 0xFF, 0xFF, 0xFF],
		[0x84, 0xFF, 0xFF, 0xFF, 0xFF],
		[0x80],
		[0xFF],
		[0x85, 0x01, 0x00, 0x00, 0x00, 0x00],
	];

	[Fact]
	public void Decode_EveryMessageOfTheCorpus_Succeeds()
	{
		foreach (byte[] message in Corpus())
		{
			Assert.NotNull(SnmpMessage.Decode(message, _limits));
		}
	}

	[Fact]
	public void Decode_EveryTruncation_FailsWithDecodeExceptionOnly()
	{
		byte[][] corpus = Corpus();
		WarmUp(corpus);

		for (int message = 0; message < corpus.Length; message++)
		{
			for (int length = 0; length < corpus[message].Length; length++)
			{
				Assert.False(Check(corpus[message].AsMemory(0, length), $"message {message} cut to {length}"));
			}
		}
	}

	[Fact]
	public void Decode_EverySingleOctetChange_FailsOnlyWithDecodeException()
	{
		byte[][] corpus = Corpus();
		WarmUp(corpus);

		for (int message = 0; message < corpus.Length; message++)
		{
			byte[] input = corpus[message];
			for (int offset = 0; offset < input.Length; offset++)
			{
				byte original = input[offset];
				for (int value = 0; value <= byte.MaxValue; value++)
				{
					input[offset] = (byte)value;
					_ = Check(input, $"message {message}, octet {offset} set to {value}");
				}

				input[offset] = original;
			}
		}
	}

	[Fact]
	public void Decode_EveryLengthReplacedByAnExtreme_FailsOnlyWithDecodeException()
	{
		byte[][] corpus = Corpus();
		WarmUp(corpus);

		for (int message = 0; message < corpus.Length; message++)
		{
			Node root = Parse(corpus[message]);
			foreach (Node target in All(root))
			{
				foreach (byte[] length in _lengthOctets)
				{
					// The lengths around the element are written for its new size, so that the decoder gets as far as the element.
					byte[] input = Write(root, target, (tag, content) => [tag, .. length, .. content]);
					_ = Check(input, $"message {message} with length {Convert.ToHexString(length)}");
				}
			}
		}
	}

	[Fact]
	public void Decode_DuplicatedAndNestedElements_FailsOnlyWithDecodeException()
	{
		byte[][] corpus = Corpus();
		WarmUp(corpus);

		for (int message = 0; message < corpus.Length; message++)
		{
			Node root = Parse(corpus[message]);
			foreach (Node target in All(root))
			{
				byte[] twice = Write(root, target, static (tag, content) => [.. MiniBer.Tlv(tag, content), .. MiniBer.Tlv(tag, content)]);
				_ = Check(twice, $"message {message} with an element twice");

				for (int depth = 1; depth <= _limits.MaxDepth + 1; depth++)
				{
					byte[] nested = Write(root, target, (tag, content) => Nest(MiniBer.Tlv(tag, content), depth));
					_ = Check(nested, $"message {message} with an element {depth} sequences deeper");
				}
			}
		}
	}

	// A GetRequest nests message, PDU, binding list and binding: four deep.
	[Fact]
	public void Decode_AMessageAtTheDepthLimit_IsAccepted_AndRefusedOneLower()
	{
		byte[] message = Vectors.Hex(Vectors.V2C_GET_SYS_DESCR);

		Assert.NotNull(SnmpMessage.Decode(message, new SnmpLimits { MaxDepth = 4 }));
		_ = Assert.Throws<SnmpDecodeException>(() => SnmpMessage.Decode(message, new SnmpLimits { MaxDepth = 3 }));
	}

	[Fact]
	public void Decode_TheMostBindingsAndOneMore_StaysInsideTheBounds()
	{
		byte[] binding = MiniBer.Sequence(MiniBer.Oid("1.3"), MiniBer.Null());

		byte[] most = Message(1, Response([.. Enumerable.Repeat(binding, _limits.MaxVarBinds)]));
		byte[] more = Message(1, Response([.. Enumerable.Repeat(binding, _limits.MaxVarBinds + 1)]));
		WarmUp([most]);

		Assert.True(Check(most, "the most bindings"));
		Assert.False(Check(more, "one binding too many"));
	}

	[Fact]
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A repeatable sequence of test input, not a secret.")]
	public void Decode_10000RandomBuffersAndMutationsOfSeed161803_FailsOnlyWithDecodeException()
	{
		byte[][] corpus = Corpus();
		WarmUp(corpus);
		Random random = new(SEED);
		int longest = 2 * _limits.MaxReceiveSize;
		byte[] noise = new byte[2 * longest];
		random.NextBytes(noise);

		for (int round = 0; round < ROUNDS; round++)
		{
			int length = random.Next(longest + 1);
			_ = Check(noise.AsMemory(random.Next(noise.Length - length + 1), length), $"random buffer {round}");

			// Noise rarely gets past the first octet, so a message with several octets changed goes with each buffer.
			byte[] mutated = [.. corpus[random.Next(corpus.Length)]];
			for (int change = random.Next(2, 9); change > 0; change--)
			{
				mutated[random.Next(mutated.Length)] = (byte)random.Next(byte.MaxValue + 1);
			}

			_ = Check(mutated, $"mutation {round}");
		}
	}

	// Decodes one input, holds it to the bounds on the exception, the work and the memory, and tells whether it was accepted.
	private static bool Check(ReadOnlyMemory<byte> input, string change)
	{
		bool accepted = false;
		long steps = BerReader.Steps;
		long allocated = GC.GetAllocatedBytesForCurrentThread();
		try
		{
			_ = SnmpMessage.Decode(input, _limits);
			accepted = true;
		}
		catch (SnmpDecodeException)
		{
			// The one way a decode may fail.
		}
		catch (Exception exception) when (exception is not SnmpDecodeException)
		{
			throw new InvalidOperationException($"{exception.GetType().Name} escaped the decoder: {Describe(input, change)}", exception);
		}

		long spent = GC.GetAllocatedBytesForCurrentThread() - allocated;
		long taken = BerReader.Steps - steps;

		// An element has at least a tag and a length octet, and one request more can be the one that fails.
		if (taken > (input.Length / 2) + 1)
		{
			Assert.Fail($"{taken} elements were asked for: {Describe(input, change)}");
		}

		if (spent > FIXED_ALLOCATION + ((long)ALLOCATION_PER_OCTET * input.Length))
		{
			Assert.Fail($"{spent} bytes were allocated: {Describe(input, change)}");
		}

		return accepted;
	}

	private static string Describe(ReadOnlyMemory<byte> input, string change) =>
		$"{change}, {input.Length} octets starting {Convert.ToHexString(input.Span[..Math.Min(input.Length, 256)])}";

	// The first decodes of a process and of a thread build caches, which are not what the allocation bound is about.
	private static void WarmUp(byte[][] corpus)
	{
		foreach (byte[] message in corpus)
		{
			_ = Check(message, "warm-up");
		}

		_ = Assert.Throws<SnmpDecodeException>(static () => SnmpMessage.Decode(new byte[] { 0x30 }, _limits));
	}

	// The GetRequest, the GetBulk of RFC 3417 in a message, every type of value, version 1 and an empty list.
	private static byte[][] Corpus()
	{
		byte[] oid = MiniBer.Oid("1.3.6.1.2.1.1.1.0");
		byte[][] values =
		[
			MiniBer.Integer(-1),
			MiniBer.OctetString(new byte[130]),
			MiniBer.Null(),
			MiniBer.Oid("1.3.6.1.4.1.4294967295"),
			MiniBer.Tlv(0x40, [192, 0, 2, 1]),
			MiniBer.Unsigned(uint.MaxValue, 0x41),
			MiniBer.Unsigned(1, 0x42),
			MiniBer.Unsigned(100, 0x43),
			MiniBer.Tlv(0x44, [1, 2, 3]),
			MiniBer.Unsigned(ulong.MaxValue, 0x46),
			MiniBer.Null(0x80),
			MiniBer.Null(0x81),
			MiniBer.Null(0x82),
			MiniBer.Tlv(0x45, [7]),
		];

		return
		[
			Vectors.Hex(Vectors.V2C_GET_SYS_DESCR),
			Message(1, Vectors.Hex(Vectors.RFC3417_GET_BULK)),
			Message(1, Response([.. values.Select(value => MiniBer.Sequence(oid, value))])),
			Message(0, Response([MiniBer.Sequence(oid, MiniBer.Integer(5))])),
			Message(1, Response([])),
		];
	}

	private static byte[] Message(int version, byte[] pdu) => MiniBer.Sequence(MiniBer.Integer(version), MiniBer.OctetString("public"u8), pdu);

	private static byte[] Response(byte[][] bindings) =>
		MiniBer.Constructed(0xA2, MiniBer.Integer(1), MiniBer.Integer(0), MiniBer.Integer(0), MiniBer.Sequence(bindings));

	private static byte[] Nest(byte[] element, int depth)
	{
		for (int i = 0; i < depth; i++)
		{
			element = MiniBer.Sequence(element);
		}

		return element;
	}

	private static Node Parse(byte[] message)
	{
		MiniBer.Element element = Assert.Single(MiniBer.Read(message));
		return Parse(element);
	}

	private static Node Parse(MiniBer.Element element) =>
		new(element.Tag, element.Content, (element.Tag & 0x20) == 0 ? [] : [.. MiniBer.Read(element.Content).Select(Parse)]);

	private static IEnumerable<Node> All(Node node) => node.Children.SelectMany(All).Prepend(node);

	// Writes the tree with minimal lengths, except that the target is written as the change says.
	private static byte[] Write(Node node, Node target, Func<byte, byte[], byte[]> change)
	{
		byte[] content = (node.Tag & 0x20) == 0 ? node.Content : [.. node.Children.SelectMany(child => Write(child, target, change))];
		return ReferenceEquals(node, target) ? change(node.Tag, content) : MiniBer.Tlv(node.Tag, content);
	}

	private sealed class Node(byte tag, byte[] content, Node[] children)
	{
		public byte Tag { get; } = tag;

		public byte[] Content { get; } = content;

		public Node[] Children { get; } = children;
	}
}
