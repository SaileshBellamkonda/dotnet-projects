// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Sftp.Protocol.Tests;

// Specification: draft-ietf-secsh-filexfer-02 section 3. Packets on a stream, and changed bytes at every layer.
public sealed partial class Version3CodecTests
{
	private const int MUTATIONS = 40_000;

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	[Trait("Case", "TC-SFTP3-024")]
	public async Task PacketsWritten_AreReadBack_AlsoWhenTheStreamGivesOneByteAtATime()
	{
		// The least a server has to take.
		byte[] large = [.. Enumerable.Range(0, 34000).Select(static i => (byte)i)];
		using MemoryStream stream = new();
		SshSftpPacketTransport writing = new(stream);
		await writing.WriteAsync(large, Token);
		await writing.WriteAsync(Content, Token);

		using Trickle slow = new(stream.ToArray());
		SshSftpPacketTransport reading = new(slow);

		Assert.Equal(large, (await reading.ReadAsync(Token))?.ToArray());
		Assert.Equal(Content, (await reading.ReadAsync(Token))?.ToArray());
		Assert.Null(await reading.ReadAsync(Token));
		await Assert.ThrowsAsync<ArgumentException>(async () => await writing.WriteAsync(default, Token));
	}

	[Theory]
	[InlineData(new byte[] { 0, 0, 0 })]
	[InlineData(new byte[] { 0, 0, 0, 0 })]
	[InlineData(new byte[] { 0, 0, 0, 2, 1 })]
	[InlineData(new byte[] { 0, 0, 0, 5 })]
	[InlineData(new byte[] { 0, 0, 0, 17 })]
	[InlineData(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 1 })]
	[Trait("Case", "TC-SFTP3-025")]
	public async Task LengthThatCannotBeRead_IsABadMessage(byte[] bytes)
	{
		using MemoryStream stream = new(bytes);
		SshSftpPacketTransport transport = new(stream, maximumPacketLength: 16);

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(async () => await transport.ReadAsync(Token));

		Assert.Equal(SshSftpStatusCode.BadMessage, failure.Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-025")]
	public async Task LengthAtTheLimit_IsRead()
	{
		using MemoryStream stream = new(new PeerDataWriter().WriteString(new byte[16]).ToArray());

		Assert.Equal(16, (await new SshSftpPacketTransport(stream, maximumPacketLength: 16).ReadAsync(Token))?.Length);
	}

	// Whatever the bytes, a packet is read or refused by the exception of the protocol, and nothing else comes out.
	[Fact]
	[Trait("Case", "TC-SFTP3-026")]
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seed gives the same changes at every run.")]
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any other exception is the failure the test reports.")]
	public void ChangedPackets_AreReadOrRefusedByTheProtocolException()
	{
		byte[][] seeds = [.. Packets().Values.Select(static packet => packet.Layout)];
		Random random = new(20261223);
		int refused = 0;

		for (int i = 0; i < MUTATIONS; i++)
		{
			byte[] packet = Mutate(seeds[i % seeds.Length], random);

			try
			{
				_ = SshSftpCodec.Decode(packet, VERSION);
			}
			catch (SshSftpException)
			{
				refused++;
			}
			catch (Exception exception)
			{
				Assert.Fail($"{exception.GetType().Name} for {Convert.ToHexString(packet)}: {exception.Message}");
			}
		}

		// The changes reach both outcomes.
		Assert.InRange(refused, MUTATIONS / 10, MUTATIONS - (MUTATIONS / 10));
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-025")]
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seed gives the same changes at every run.")]
	public async Task ChangedStreams_EndOrAreRefusedByTheProtocolException()
	{
		using MemoryStream original = new();
		SshSftpPacketTransport writing = new(original);

		foreach ((_, byte[] layout) in Packets().Values)
		{
			await writing.WriteAsync(layout, Token);
		}

		byte[] seed = original.ToArray();
		Random random = new(20261223);

		for (int i = 0; i < MUTATIONS / 20; i++)
		{
			using MemoryStream stream = new(Mutate(seed, random));
			SshSftpPacketTransport transport = new(stream, maximumPacketLength: 4096);

			try
			{
				while (await transport.ReadAsync(Token) is ReadOnlyMemory<byte> packet)
				{
					Assert.InRange(packet.Length, 1, 4096);
					_ = SshSftpCodec.Decode(packet, VERSION);
				}
			}
			catch (SshSftpException)
			{
				// Refused, which is one of the two ways it ends.
			}
		}
	}

	// One to four changes: a bit, a byte, a length made huge or small, a cut or a tail.
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seed gives the same changes at every run.")]
	private static byte[] Mutate(byte[] seed, Random random)
	{
		List<byte> bytes = [.. seed];

		for (int change = random.Next(1, 5); change > 0; change--)
		{
			int at = bytes.Count == 0 ? 0 : random.Next(bytes.Count);

			switch (bytes.Count == 0 ? 5 : random.Next(6))
			{
				case 0:
					bytes[at] ^= (byte)(1 << random.Next(8));
					break;

				case 1:
					bytes[at] = (byte)random.Next(256);
					break;

				case 2:
					byte fill = random.Next(2) == 0 ? (byte)0xFF : (byte)0;

					for (int i = at; i < Math.Min(at + 4, bytes.Count); i++)
					{
						bytes[i] = fill;
					}

					break;

				case 3:
					bytes.RemoveRange(at, bytes.Count - at);
					break;

				case 4:
					bytes.RemoveAt(at);
					break;

				default:
					byte[] added = new byte[random.Next(1, 16)];
					random.NextBytes(added);
					bytes.InsertRange(at, added);
					break;
			}
		}

		return [.. bytes];
	}

	// A stream that hands out one byte for each read, as a channel may.
	private sealed class Trickle(byte[] bytes) : MemoryStream(bytes)
	{
		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
			base.ReadAsync(buffer.Length > 1 ? buffer[..1] : buffer, cancellationToken);
	}
}
