// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the payload codec on hostile input: each ends in the documented exception, with a message that holds nothing of the body, and the size limit fires while the body is read.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfPayloadHostileTests
{
	private const int MAX = 1 << 20;

	private const int DEPTH = 1000;

	private const string JSON = "application/yang-data+json";

	private const string XML = "application/yang-data+xml";

	private const string MALFORMED = "The response of the device is not a well-formed document of its content type.";

	private static void Malformed(byte[] body, string contentType)
	{
		DeviceProtocolException refusal = Assert.Throws<DeviceProtocolException>(() => RestConfPayloadCodec.Decode(body, contentType, MAX));

		Assert.Equal(MALFORMED, refusal.Message);
		Assert.Null(refusal.InnerException);
	}

	/// <summary>
	/// Verifies that a document type is refused before any entity is expanded or fetched: the billion laughs and an external entity.
	/// </summary>
	/// <param name="document">The document.</param>
	[Theory]
	[InlineData("<!DOCTYPE a [<!ENTITY l \"lol\"><!ENTITY l1 \"&l;&l;&l;&l;&l;&l;&l;&l;&l;&l;\"><!ENTITY l2 \"&l1;&l1;&l1;&l1;&l1;&l1;&l1;&l1;&l1;&l1;\">]><a xmlns=\"urn:x\">&l2;</a>")]
	[InlineData("<!DOCTYPE a [<!ENTITY e SYSTEM \"file:///etc/passwd\">]><a xmlns=\"urn:x\">&e;</a>")]
	[InlineData("<!DOCTYPE a SYSTEM \"http://device.invalid/a.dtd\"><a xmlns=\"urn:x\"/>")]
	public void ADocumentType_IsRefused(string document) => Malformed(Encoding.UTF8.GetBytes(document), XML);

	/// <summary>
	/// Verifies that nesting is bounded in both encodings.
	/// </summary>
	[Fact]
	public void DeepNesting_IsRefused()
	{
		Malformed(Encoding.UTF8.GetBytes($"{{\"a\":{new string('[', DEPTH)}{new string(']', DEPTH)}}}"), JSON);
		Malformed(Encoding.UTF8.GetBytes($"<a xmlns=\"urn:x\">{string.Concat(Enumerable.Repeat("<a>", DEPTH))}{string.Concat(Enumerable.Repeat("</a>", DEPTH))}</a>"), XML);
	}

	/// <summary>
	/// Verifies that bytes that are not UTF-8 are refused (RFC 8040 section 5.2).
	/// </summary>
	[Fact]
	public void InvalidUtf8_IsRefused()
	{
		Malformed([.. "{\"a\":\""u8, 0xC3, 0x28, .. "\"}"u8], JSON);
		Malformed([.. "<a xmlns=\"urn:x\">"u8, 0xFF, .. "</a>"u8], XML);
		Malformed([], JSON);
		Malformed([], XML);
	}

	/// <summary>
	/// Verifies that a body over the limit is refused when it is decoded.
	/// </summary>
	[Fact]
	public void ABodyOverTheLimit_IsNotParsed()
	{
		DeviceOutputLimitExceededException refusal = Assert.Throws<DeviceOutputLimitExceededException>(static () => RestConfPayloadCodec.Decode("{\"a\":1}"u8.ToArray(), JSON, 6));

		Assert.Equal("The response of the device is larger than RestConfOptions.MaxResponseBytes.", refusal.Message);
	}

	/// <summary>
	/// Verifies that reading stops at the limit, whatever the declared length says: a body of 100 MiB behind no length or a small one is not read to its end, and a declared length over the limit is refused unread.
	/// </summary>
	/// <param name="declared">The declared length.</param>
	/// <param name="mostRead">The most bytes that may be taken from the body.</param>
	[Theory]
	[InlineData(null, MAX + 1)]
	[InlineData(10L, MAX + 1)]
	[InlineData(100L << 20, 0)]
	[InlineData(long.MaxValue, 0)]
	public async Task ReadAsync_StopsAtTheLimit(long? declared, int mostRead)
	{
		// Arrange
		using EndlessStream body = new(100L << 20);

		// Act
		_ = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => RestConfPayloadCodec.ReadAsync(body, declared, MAX, TestContext.Current.CancellationToken));

		// Assert
		Assert.InRange(body.Served, 0, mostRead);
	}

	/// <summary>
	/// Verifies that a body within the limit is read whole although its declared length is smaller.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithASmallerDeclaredLength_ReadsWhatArrives()
	{
		// Arrange
		using EndlessStream body = new(MAX);

		// Act
		ReadOnlyMemory<byte> read = await RestConfPayloadCodec.ReadAsync(body, 10, MAX, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(MAX, read.Length);
	}

	/// <summary>
	/// Feeds random bytes and damaged valid documents, with a fixed seed: every case either decodes or ends in the protocol exception.
	/// </summary>
	[Fact]
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A fixed seed makes the cases the same in every run.")]
	public void Fuzz_EndsInTheDocumentedExceptionOrDecodes()
	{
		// Arrange
		Random random = new(20261220);
		byte[][] seeds =
		[
			[.. """{"m:top":{"list":[{"name":"é","n":1.5e3,"e":[null]}],"text":"a\u0041"}}"""u8],
			[.. """<top xmlns="urn:x" xmlns:p="urn:y"><list p:a="1"><name>é&amp;</name></list><!--c--><![CDATA[x]]></top>"""u8],
		];
		List<string> unexpected = [];

		// Act
		for (int run = 0; run < 500; run++)
		{
			byte[] body = run % 5 == 0 ? new byte[random.Next(200)] : [.. seeds[run % 2]];
			if (run % 5 == 0)
			{
				random.NextBytes(body);
			}
			else
			{
				for (int change = random.Next(1, 6); change > 0; change--)
				{
					body[random.Next(body.Length)] = run % 2 == 0 ? (byte)random.Next(256) : (byte)"<>&\"'{}[]:/\\?!= u0d8"[random.Next(20)];
				}

				body = body[..random.Next(body.Length / 2, body.Length + 1)];
			}

			foreach (string contentType in new[] { JSON, XML })
			{
				Exception? failure = Record.Exception(() => RestConfPayloadCodec.Decode(body, contentType, MAX));
				if (failure is not (null or DeviceProtocolException))
				{
					unexpected.Add($"run {run}, {contentType}: {failure.GetType().Name}");
				}
			}
		}

		// Assert
		Assert.Empty(unexpected);
	}

	// A body of a given size that is made as it is read, so that nothing has to hold it.
	private sealed class EndlessStream(long length) : Stream
	{
		public long Served { get; private set; }

		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => false;

		public override long Length => throw new NotSupportedException();

		public override long Position { get => Served; set => throw new NotSupportedException(); }

		public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

		public override int Read(Span<byte> buffer)
		{
			int read = (int)Math.Min(buffer.Length, length - Served);
			buffer[..read].Fill((byte)' ');
			Served += read;
			return read;
		}

		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => ValueTask.FromResult(Read(buffer.Span));

		public override void Flush()
		{
		}

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}
}
