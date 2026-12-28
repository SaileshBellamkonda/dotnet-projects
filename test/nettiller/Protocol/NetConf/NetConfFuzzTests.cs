// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Random and damaged input against the framing (RFC 6242) and the XML layer (RFC 6241). The seeds are fixed, so a failing case comes back with its number; each case allows only the documented exceptions, and the reader may not
/// take more bytes from the peer than the message limit allows for.
/// </summary>
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A fuzz test needs a repeatable sequence, not a secret one.")]
public sealed class NetConfFuzzTests
{
	private const int CASES = 500;

	private const int LIMIT = 1024;

	// One byte of a message costs at most five bytes of chunked framing, and the reader reads ahead by one buffer.
	private const int MOST_BYTES_READ = (5 * LIMIT) + (2 * 8192);

	private const string HELLO =
		"<hello xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><capabilities><capability>urn:ietf:params:netconf:base:1.1</capability><capability>urn:ietf:params:netconf:capability:candidate:1.0</capability>"
		+ "</capabilities><session-id>4</session-id></hello>";

	private const string REPLY =
		"<rpc-reply xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\" message-id=\"1\"><rpc-error><error-type>protocol</error-type><error-tag>lock-denied</error-tag><error-severity>error</error-severity>"
		+ "<error-message>held</error-message><error-info><session-id>7</session-id></error-info></rpc-error><data><top xmlns=\"urn:example\">v</top></data></rpc-reply>";

	private static readonly string[] _fragments =
	[
		"<a xmlns=\"urn:x\">", "</a>", "<b xmlns=\"urn:x\"/>", "<b/>", "text", " ", "<config>", "</config>", "</w>", "<w>", "<!DOCTYPE d [<!ENTITY e \"x\">]>", "&e;", "&amp;", "&", "<?pi x?>", "<?xml version=\"1.0\"?>",
		"<!-- c -->", "<![CDATA[", "]]>", "]]>]]>", "\u0000", "\uD800", "\uFFFE", " nc:operation=\"delete\"", " xmlns:nc=\"urn:ietf:params:xml:ns:netconf:base:1.0\"", " operation=\"merge\"", "<", ">", "\"", "\n##\n",
	];

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task FrameReader_RandomBytes(bool chunked)
	{
		NetConfFraming framing = chunked ? NetConfFraming.Chunked : NetConfFraming.EndOfMessage;
		Random random = new(1001 + (int)framing);
		for (int number = 0; number < CASES; number++)
		{
			byte[] bytes = Bytes(random, random.Next(0, 3 * LIMIT), framing == NetConfFraming.Chunked ? "\n#0123456789]>ab "u8 : "]>ab <\n "u8);
			await ReadAllAsync(new FuzzStream(random, bytes, Filler(random)), framing, number).ConfigureAwait(true);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task FrameReader_ValidStreams_ComeBackAsSent(bool chunked)
	{
		NetConfFraming framing = chunked ? NetConfFraming.Chunked : NetConfFraming.EndOfMessage;
		Random random = new(2001 + (int)framing);
		for (int number = 0; number < CASES; number++)
		{
			(byte[] stream, List<byte[]> messages) = Frames(random, framing);

			List<byte[]> read = await ReadAllAsync(new FuzzStream(random, stream, filler: null), framing, number).ConfigureAwait(true);

			Assert.Equal(messages, read);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task FrameReader_DamagedStreams(bool chunked)
	{
		NetConfFraming framing = chunked ? NetConfFraming.Chunked : NetConfFraming.EndOfMessage;
		Random random = new(3001 + (int)framing);
		for (int number = 0; number < CASES; number++)
		{
			(byte[] stream, _) = Frames(random, framing);

			await ReadAllAsync(new FuzzStream(random, Damage(random, stream), Filler(random)), framing, number).ConfigureAwait(true);
		}
	}

	[Fact]
	public async Task Hello()
	{
		Random random = new(4001);
		NetConfOptions options = new() { MaxMessageBytes = LIMIT };
		for (int number = 0; number < CASES; number++)
		{
			byte[] hello = number % 5 == 0 ? Bytes(random, random.Next(0, 3 * LIMIT), "<>/=\"hello ]"u8) : Damage(random, Encoding.UTF8.GetBytes(HELLO));
			await using FuzzStream stream = new(random, [.. hello, .. "]]>]]>"u8], Filler(random));

			Exception? failure = await Record.ExceptionAsync(async () => await (await NetConfSession.OpenAsync(stream, options, TimeProvider.System, Token).ConfigureAwait(true)).DisposeAsync().ConfigureAwait(true))
				.ConfigureAwait(true);

			Assert.True(failure is null or DeviceProtocolException or DeviceUnsupportedException or DeviceConnectionException, Describe(number, failure));
			Assert.True(stream.Served <= MOST_BYTES_READ, Describe(number, failure));
			Assert.True(stream.Disposed, Describe(number, failure));
		}
	}

	[Fact]
	public void ReplyAndRpcError()
	{
		Random random = new(5001);
		for (int number = 0; number < CASES; number++)
		{
			byte[] message = number % 5 == 0 ? Bytes(random, random.Next(0, 3 * LIMIT), "<>/=\"rpc-reply "u8) : Damage(random, Encoding.UTF8.GetBytes(REPLY));
			NetConfReply? reply = null;

			Exception? failure = Record.Exception(() => reply = NetConfReply.Parse(message, LIMIT));

			Assert.True(failure is null or DeviceProtocolException or DeviceOutputLimitExceededException, Describe(number, failure));
			Assert.True(reply is null || (reply.Errors.Count <= 64 && reply.Errors.All(static error => error.Message is null || error.Message.Length <= 1024)), Describe(number, failure));
		}
	}

	[Fact]
	public void SubtreeFilter_IsRefusedOrMakesAWellFormedRequest()
	{
		Random random = new(6001);
		for (int number = 0; number < CASES; number++)
		{
			NetConfFilter filter = new() { Subtree = Text(random) };

			AssertRefusedOrSent(number, () => filter.Validate(LIMIT), filter.Write);
		}
	}

	[Fact]
	public void XPathFilter_IsRefusedOrMakesAWellFormedRequest()
	{
		Random random = new(7001);
		string[] prefixes = ["if", "a", "xml", "xmlns", "", "a:b", "1", "p\u0000", "p\uD800"];
		for (int number = 0; number < CASES; number++)
		{
			NetConfFilter filter = new()
			{
				XPath = Text(random),
				Namespaces = number % 3 == 0 ? new Dictionary<string, string> { [prefixes[random.Next(prefixes.Length)]] = number % 2 == 0 ? "urn:x" : Text(random) } : new Dictionary<string, string>(),
			};

			AssertRefusedOrSent(number, () => filter.Validate(LIMIT), filter.Write);
		}
	}

	[Fact]
	public void Edit_IsRefusedOrMakesAWellFormedRequest()
	{
		Random random = new(8001);
		for (int number = 0; number < CASES; number++)
		{
			NetConfEditRequest request = new() { ConfigXml = number % 2 == 0 ? Text(random) : $"<a xmlns=\"urn:x\">{Text(random)}</a>" };
			NetConfEdit? edit = null;

			AssertRefusedOrSent(number, () => edit = NetConfEditBuilder.Prepare(request, LIMIT), writer => NetConfEditBuilder.Write(writer, request, edit!));
		}
	}

	// What a validator accepts must be writable, and what is written must be XML.
	private static void AssertRefusedOrSent(int number, Action validate, Action<System.Xml.XmlWriter> write)
	{
		Exception? refusal = Record.Exception(validate);
		if (refusal is not null)
		{
			Assert.True(refusal is DeviceUnsupportedException, Describe(number, refusal));
			return;
		}

		Exception? failure = Record.Exception(() => _ = XElement.Parse(Encoding.UTF8.GetString(NetConfXmlWriterFactory.Rpc("1", write))));

		Assert.True(failure is null, Describe(number, failure));
	}

	private static string Describe(int number, Exception? failure) => string.Create(CultureInfo.InvariantCulture, $"case {number}: {failure}");

	private static async Task<List<byte[]>> ReadAllAsync(FuzzStream stream, NetConfFraming framing, int number)
	{
		NetConfFrameReader reader = new(stream, LIMIT) { Framing = framing };
		List<byte[]> messages = [];
		Exception? failure = await Record.ExceptionAsync(async () =>
		{
			// The stream ends or is cut off, so this ends.
			while (stream.Served <= MOST_BYTES_READ && await reader.ReadMessageAsync(Token).ConfigureAwait(false) is { } message)
			{
				Assert.True(message.Length <= LIMIT, "A message is longer than the limit.");
				messages.Add(message);
				if (messages.Count > 64)
				{
					break;
				}
			}
		}).ConfigureAwait(false);

		Assert.True(failure is null or DeviceProtocolException or DeviceOutputLimitExceededException or DeviceConnectionException, Describe(number, failure));

		// A run of short messages may take more than one limit; a failure or a single message may not.
		Assert.True(messages.Count > 0 || stream.Served <= MOST_BYTES_READ, Describe(number, failure));
		return messages;
	}

	private static (byte[] Stream, List<byte[]> Messages) Frames(Random random, NetConfFraming framing)
	{
		List<byte> stream = [];
		List<byte[]> messages = [];
		for (int count = random.Next(1, 4); count > 0; count--)
		{
			// It starts with a tag, as end-of-message framing drops white space ahead of a document.
			byte[] message = [(byte)'<', .. Bytes(random, random.Next(0, 200), framing == NetConfFraming.Chunked ? "\n#]>ab <"u8 : "ab <>\n#"u8)];
			messages.Add(message);
			if (framing == NetConfFraming.EndOfMessage)
			{
				stream.AddRange([.. message, .. "]]>]]>"u8]);
				continue;
			}

			for (int offset = 0; offset < message.Length;)
			{
				int size = random.Next(1, message.Length - offset + 1);
				stream.AddRange(Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"\n#{size}\n")));
				stream.AddRange(message.AsSpan(offset, size));
				offset += size;
			}

			stream.AddRange("\n##\n"u8);
		}

		return ([.. stream], messages);
	}

	private static byte[] Damage(Random random, byte[] original)
	{
		List<byte> bytes = [.. original];
		for (int changes = random.Next(1, 4); changes > 0 && bytes.Count > 0; changes--)
		{
			int at = random.Next(bytes.Count);
			switch (random.Next(6))
			{
				case 0:
					bytes[at] = (byte)random.Next(256);
					break;
				case 1:
					bytes.RemoveRange(at, random.Next(1, bytes.Count - at + 1));
					break;
				case 2:
					bytes.InsertRange(at, Encoding.UTF8.GetBytes(_fragments[random.Next(_fragments.Length)]));
					break;
				case 3:
					bytes.InsertRange(at, bytes.GetRange(at, random.Next(1, bytes.Count - at + 1)));
					break;
				case 4:
					bytes.RemoveRange(at, bytes.Count - at);
					break;
				default:
					// A size far past every limit.
					bytes.InsertRange(at, "\n#4294967295\n"u8.ToArray());
					break;
			}
		}

		return [.. bytes];
	}

	private static byte[] Bytes(Random random, int length, ReadOnlySpan<byte> often)
	{
		byte[] bytes = new byte[length];
		for (int i = 0; i < length; i++)
		{
			bytes[i] = random.Next(20) == 0 ? (byte)random.Next(256) : often[random.Next(often.Length)];
		}

		return bytes;
	}

	// What a peer that never stops sends after the input of the case.
	private static byte[]? Filler(Random random) => random.Next(5) switch
	{
		0 => "a"u8.ToArray(),
		1 => " "u8.ToArray(),
		2 => "\n#4\nabcd"u8.ToArray(),
		3 => "]]>]]"u8.ToArray(),
		_ => null,
	};

	private static string Text(Random random)
	{
		StringBuilder text = new();
		for (int count = random.Next(0, 8); count > 0; count--)
		{
			_ = random.Next(10) == 0 ? text.Append((char)random.Next(0x10000)) : text.Append(_fragments[random.Next(_fragments.Length)]);
		}

		return text.ToString();
	}

	// Serves the input in pieces of random sizes, then the filler again and again, and counts what was taken. It gives up after a megabyte, so that a reader without a bound fails a case and does not use up the memory.
	private sealed class FuzzStream(Random random, byte[] input, byte[]? filler) : Stream
	{
		private const int MOST_SERVED = 1024 * 1024;

		public int Served { get; private set; }

		public bool Disposed { get; private set; }

		public override bool CanRead => true;

		public override bool CanWrite => true;

		public override bool CanSeek => false;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

		public override int Read(Span<byte> buffer)
		{
			int most = Math.Min(buffer.Length, random.Next(1, 512));
			int count = 0;
			while (count < most && Served < MOST_SERVED && (Served < input.Length || filler is not null))
			{
				buffer[count++] = Served < input.Length ? input[Served] : filler![(Served - input.Length) % filler.Length];
				Served++;
			}

			return count;
		}

		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => ValueTask.FromResult(Read(buffer.Span));

		public override void Write(byte[] buffer, int offset, int count)
		{
		}

		public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

		public override void Flush()
		{
		}

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		protected override void Dispose(bool disposing)
		{
			Disposed = true;
			base.Dispose(disposing);
		}
	}
}
