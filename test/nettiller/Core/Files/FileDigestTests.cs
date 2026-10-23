// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Tests of <see cref="ContentHasher"/>, <see cref="DigestingWriteStream"/> and <see cref="DigestingReadStream"/>: the hashing that happens while the content streams.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA5351:Do not use broken cryptographic algorithms", Justification = "The test compares against the framework's MD5 for the digest that a device prints.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Seeded pseudo-random data makes the tests reproducible; nothing here is security related.")]
public sealed class FileDigestTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static byte[] Content(int length, int seed)
	{
		byte[] content = new byte[length];
		new Random(seed).NextBytes(content);
		return content;
	}

	#region ComputeAsync

	/// <summary>
	/// Verifies the digests of the empty input and of "abc" against their known values.
	/// </summary>
	[Theory]
	[InlineData("", "E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855", "D41D8CD98F00B204E9800998ECF8427E")]
	[InlineData("abc", "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD", "900150983CD24FB0D6963F7D28E17F72")]
	public async Task ComputeAsync_WithKnownVectors_ReturnsUpperCaseDigests(string text, string sha256, string md5)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		using MemoryStream stream = new(Encoding.ASCII.GetBytes(text));

		// Act
		ContentDigests digests = await ContentHasher.ComputeAsync(stream, includeMd5: true, Ct);

		// Assert
		Assert.Equal(sha256, digests.Sha256);
		Assert.Equal(md5, digests.Md5);
		Assert.Equal(text.Length, digests.Length);
	}

	/// <summary>
	/// Verifies that MD5 is computed only on request and that asking for it by algorithm then fails.
	/// </summary>
	[Fact]
	public async Task ComputeAsync_WithoutMd5_LeavesMd5EmptyAndRefusesToSelectIt()
	{
		// Arrange
		using MemoryStream stream = new([1, 2, 3]);

		// Act
		ContentDigests digests = await ContentHasher.ComputeAsync(stream, includeMd5: false, Ct);

		// Assert
		Assert.Null(digests.Md5);
		Assert.Equal(digests.Sha256, digests.For(FileHashAlgorithm.Sha256));
		Assert.Throws<InvalidOperationException>(() => digests.For(FileHashAlgorithm.Md5));
	}

	/// <summary>
	/// Verifies that content larger than the read buffer is hashed in several reads to the same digest the framework computes in one.
	/// </summary>
	[Fact]
	public async Task ComputeAsync_WithLargeContent_MatchesTheFrameworkDigests()
	{
		// Arrange
		byte[] content = Content(500_000, 7);
		using MemoryStream stream = new(content);

		// Act
		ContentDigests digests = await ContentHasher.ComputeAsync(stream, includeMd5: true, Ct);

		// Assert
		Assert.Equal(Convert.ToHexString(SHA256.HashData(content)), digests.Sha256);
		Assert.Equal(Convert.ToHexString(MD5.HashData(content)), digests.Md5);
		Assert.Equal(content.Length, digests.Length);
	}

	#endregion

	#region DigestingWriteStream

	/// <summary>
	/// Verifies that the digesting write stream forwards every write unchanged and digests exactly what passed through.
	/// </summary>
	[Fact]
	public async Task DigestingWriteStream_WithWrites_ForwardsAndDigests()
	{
		// Arrange
		byte[] content = Content(70_000, 11);
		using MemoryStream sink = new();
		await using DigestingWriteStream stream = new(sink, includeMd5: true);

		// Act
		await stream.WriteAsync(content.AsMemory(0, 1000), Ct);
		await stream.WriteAsync(content.AsMemory(1000, 30_000), Ct);
		await stream.WriteAsync(content.AsMemory(31_000), Ct);
		await stream.FlushAsync(Ct);
		ContentDigests digests = stream.Complete();

		// Assert
		Assert.Equal(content, sink.ToArray());
		Assert.Equal(Convert.ToHexString(SHA256.HashData(content)), digests.Sha256);
		Assert.Equal(Convert.ToHexString(MD5.HashData(content)), digests.Md5);
		Assert.Equal(content.Length, digests.Length);
		Assert.Equal(content.Length, stream.Length);
	}

	/// <summary>
	/// Verifies that the digesting write stream is write-only.
	/// </summary>
	[Fact]
	public void DigestingWriteStream_IsWriteOnly()
	{
		// Arrange
		using MemoryStream sink = new();
		using DigestingWriteStream stream = new(sink, includeMd5: false);

		// Act and Assert
		Assert.True(stream.CanWrite);
		Assert.False(stream.CanRead);
		Assert.False(stream.CanSeek);
		Assert.Throws<NotSupportedException>(() => stream.Read(new byte[1], 0, 1));
		Assert.Throws<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
		Assert.Throws<NotSupportedException>(() => stream.SetLength(0));
		Assert.Throws<NotSupportedException>(() => stream.Position = 1);
	}

	/// <summary>
	/// Verifies that content up to the limit is accepted and the first byte beyond it is refused before it reaches the inner stream, so a device cannot send more than it announced.
	/// </summary>
	[Fact]
	public async Task DigestingWriteStream_BeyondTheLimit_RefusesTheWriteAndKeepsWhatWasWritten()
	{
		// Arrange
		using MemoryStream sink = new();
		await using DigestingWriteStream stream = new(sink, includeMd5: false, limit: 10);
		await stream.WriteAsync(new byte[6], Ct);
		await stream.WriteAsync(new byte[4], Ct);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(async () => await stream.WriteAsync(new byte[1], Ct));

		// Assert
		Assert.Equal("The device sent more data than the file holds.", exception.Message);
		Assert.Equal(10, sink.Length);
		Assert.Equal(10, stream.Length);
	}

	/// <summary>
	/// Verifies that the synchronous write path applies the same limit.
	/// </summary>
	[Fact]
	public void DigestingWriteStream_SynchronousWriteBeyondTheLimit_IsRefused()
	{
		// Arrange
		using MemoryStream sink = new();
		using DigestingWriteStream stream = new(sink, includeMd5: false, limit: 3);

		// Act and Assert
		Assert.Throws<DeviceFileTransferException>(() => stream.Write(new byte[4], 0, 4));
		Assert.Equal(0, sink.Length);
	}

	/// <summary>
	/// Verifies that a negative limit is refused.
	/// </summary>
	[Fact]
	public void DigestingWriteStream_WithANegativeLimit_Throws()
	{
		// Arrange
		using MemoryStream sink = new();

		// Act and Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => new DigestingWriteStream(sink, includeMd5: false, limit: -1));
	}

	#endregion

	#region DigestingReadStream

	/// <summary>
	/// Verifies that the digesting read stream hands out the inner content unchanged, in blocks, and digests exactly what was read.
	/// </summary>
	[Fact]
	public async Task DigestingReadStream_WithReads_ForwardsAndDigestsWhatWasRead()
	{
		// Arrange
		byte[] content = Content(200_000, 13);
		using MemoryStream inner = new(content);
		await using DigestingReadStream stream = new(inner, includeMd5: true);
		using MemoryStream copy = new();

		// Act
		await stream.CopyToAsync(copy, 4096, Ct);
		ContentDigests digests = stream.Complete();

		// Assert
		Assert.Equal(content, copy.ToArray());
		Assert.Equal(Convert.ToHexString(SHA256.HashData(content)), digests.Sha256);
		Assert.Equal(Convert.ToHexString(MD5.HashData(content)), digests.Md5);
		Assert.Equal(content.Length, digests.Length);
		Assert.Equal(content.Length, stream.Position);
	}

	/// <summary>
	/// Verifies that the digesting read stream reports the length and the position of the content before the first read, because a file channel announces the size before it sends a byte,
	/// and that a content of unknown length reports none.
	/// </summary>
	[Fact]
	public async Task DigestingReadStream_BeforeAnyRead_ReportsTheLengthAndPositionOfTheContent()
	{
		// Arrange
		byte[] content = Content(1000, 5);
		using MemoryStream inner = new(content) { Position = 100 };
		await using DigestingReadStream stream = new(inner, includeMd5: false);
		await using NonSeekableStream unknown = new();
		await using DigestingReadStream blind = new(unknown, includeMd5: false);

		// Act & Assert
		Assert.Equal(1000, stream.Length);
		Assert.Equal(100, stream.Position);
		_ = Assert.Throws<NotSupportedException>(() => blind.Length);
		_ = Assert.Throws<NotSupportedException>(() => blind.Position);
	}

	/// <summary>
	/// Verifies that the digest covers only the bytes that were read: a reader that stops early gets the digest of the prefix and not of the whole content.
	/// </summary>
	[Fact]
	public async Task DigestingReadStream_WhenTheReaderStopsEarly_DigestsOnlyThePrefix()
	{
		// Arrange
		byte[] content = Content(1000, 17);
		using MemoryStream inner = new(content);
		await using DigestingReadStream stream = new(inner, includeMd5: false);
		byte[] buffer = new byte[100];

		// Act
		int read = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: true, Ct);
		ContentDigests digests = stream.Complete();

		// Assert
		Assert.Equal(100, read);
		Assert.Equal(100, digests.Length);
		Assert.Equal(Convert.ToHexString(SHA256.HashData(content.AsSpan(0, 100))), digests.Sha256);
	}

	/// <summary>
	/// Verifies the synchronous read path digests too.
	/// </summary>
	[Fact]
	public void DigestingReadStream_SynchronousRead_Digests()
	{
		// Arrange
		byte[] content = Content(300, 19);
		using MemoryStream inner = new(content);
		using DigestingReadStream stream = new(inner, includeMd5: false);
		byte[] buffer = new byte[400];

		// Act
		int read = stream.Read(buffer, 0, buffer.Length);
		ContentDigests digests = stream.Complete();

		// Assert
		Assert.Equal(300, read);
		Assert.Equal(Convert.ToHexString(SHA256.HashData(content)), digests.Sha256);
	}

	/// <summary>
	/// Verifies that the digesting read stream is read-only and cannot seek.
	/// </summary>
	[Fact]
	public void DigestingReadStream_IsReadOnly()
	{
		// Arrange
		using MemoryStream inner = new([1]);
		using DigestingReadStream stream = new(inner, includeMd5: false);

		// Act and Assert
		Assert.True(stream.CanRead);
		Assert.False(stream.CanWrite);
		Assert.False(stream.CanSeek);
		Assert.Throws<NotSupportedException>(() => stream.Write([1], 0, 1));
		Assert.Throws<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
		Assert.Throws<NotSupportedException>(() => stream.SetLength(0));
		Assert.Throws<NotSupportedException>(() => stream.Position = 1);
		stream.Flush();
	}

	/// <summary>
	/// Verifies that a cancelled read is cancelled, not turned into an empty read.
	/// </summary>
	[Fact]
	public async Task DigestingReadStream_ReadWithACancelledToken_Throws()
	{
		// Arrange
		using MemoryStream inner = new([1, 2, 3]);
		await using DigestingReadStream stream = new(inner, includeMd5: false);
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act and Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await stream.ReadExactlyAsync(new byte[2], cancelled.Token));
	}

	#endregion

	/// <summary>A readable stream that does not know its length or position, like a network stream.</summary>
	private sealed class NonSeekableStream : Stream
	{
		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => false;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override void Flush()
		{
		}

		public override int Read(byte[] buffer, int offset, int count) => 0;

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}
}
