// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Tests of the synchronous members of <see cref="DigestingWriteStream"/>, which a provider that writes without awaiting uses: the writes, the flush and the position.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DigestingWriteStreamSynchronousTests
{
	private static readonly byte[] _content = Encoding.ASCII.GetBytes("synchronous write path of a device file");

	/// <summary>
	/// Verifies that the synchronous writes (the array form and the span form) reach the inner stream unchanged, are digested, and move the position and the length to the number of bytes written.
	/// </summary>
	[Fact]
	public void Write_WithBothSynchronousForms_ForwardsDigestsAndCountsTheBytes()
	{
		// Arrange
		using MemoryStream sink = new();
		using DigestingWriteStream stream = new(sink, includeMd5: false, limit: 100);
		ReadOnlySpan<byte> rest = _content.AsSpan(7);

		// Act
		stream.Write(_content, 0, 7);
		stream.Write(rest);
		ContentDigests digests = stream.Complete();

		// Assert
		Assert.Equal(_content, sink.ToArray());
		Assert.Equal(_content.Length, stream.Position);
		Assert.Equal(_content.Length, stream.Length);
		Assert.Equal(Convert.ToHexString(SHA256.HashData(_content)), digests.Sha256);
		Assert.Equal(_content.Length, digests.Length);
	}

	/// <summary>
	/// Verifies that the synchronous flush reaches the inner stream.
	/// </summary>
	[Fact]
	public void Flush_ForwardsToTheInnerStream()
	{
		// Arrange
		using FlushCountingStream sink = new();
		using DigestingWriteStream stream = new(sink, includeMd5: false);

		// Act
		stream.Flush();
		stream.Flush();

		// Assert
		Assert.Equal(2, sink.Flushes);
	}

	private sealed class FlushCountingStream : MemoryStream
	{
		public int Flushes { get; private set; }

		public override void Flush()
		{
			Flushes++;
			base.Flush();
		}
	}
}
