// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Files;

/// <summary>Verifies that <see cref="CappedStream"/> lets no byte past its limit, whichever way it is read or written.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The synchronous members are paths under test.")]
public sealed class CappedStreamTests
{
	/// <summary>Gets one entry for each way a stream can be written to.</summary>
	/// <value>The names of the write paths.</value>
	public static TheoryData<string> WritePaths => new("array", "span", "byte", "arrayAsync", "memoryAsync", "beginWrite");

	/// <summary>Gets one entry for each way a stream can be read.</summary>
	/// <value>The names of the read paths.</value>
	public static TheoryData<string> ReadPaths => new("array", "span", "byte", "arrayAsync", "memoryAsync", "beginRead", "copy", "copyAsync");

	/// <summary>Verifies that writes up to exactly the limit reach the inner stream.</summary>
	/// <param name="path">The write path.</param>
	[Theory]
	[MemberData(nameof(WritePaths))]
	public async Task Write_UpToTheLimit_PassesEverything(string path)
	{
		using MemoryStream inner = new();
		using CappedStream stream = new(inner, 4);

		await WriteAsync(stream, path, [1, 2, 3]).ConfigureAwait(true);
		await WriteAsync(stream, path, [4]).ConfigureAwait(true);

		Assert.Equal([1, 2, 3, 4], inner.ToArray());
		Assert.False(stream.LimitExceeded);
	}

	/// <summary>Verifies that a write past the limit throws and none of it reaches the inner stream.</summary>
	/// <param name="path">The write path.</param>
	[Theory]
	[MemberData(nameof(WritePaths))]
	public async Task Write_PastTheLimit_ThrowsAndPassesNoMore(string path)
	{
		using MemoryStream inner = new();
		using CappedStream stream = new(inner, 4);
		await WriteAsync(stream, path, [1, 2, 3, 4]).ConfigureAwait(true);

		await Assert.ThrowsAsync<IOException>(() => WriteAsync(stream, path, [5])).ConfigureAwait(true);

		Assert.True(stream.LimitExceeded);
		Assert.Equal(4, inner.Length);
	}

	/// <summary>Verifies that content of exactly the limit is read to its end.</summary>
	/// <param name="path">The read path.</param>
	[Theory]
	[MemberData(nameof(ReadPaths))]
	public async Task Read_ContentOfExactlyTheLimit_ReadsEverything(string path)
	{
		using MemoryStream inner = new([1, 2, 3, 4]);
		using CappedStream stream = new(inner, 4);
		using MemoryStream read = new();

		await ReadToEndAsync(stream, path, read).ConfigureAwait(true);

		Assert.Equal([1, 2, 3, 4], read.ToArray());
		Assert.False(stream.LimitExceeded);
	}

	/// <summary>Verifies that longer content fails, that the caller got no more than the limit, and that it stays failed.</summary>
	/// <param name="path">The read path.</param>
	[Theory]
	[MemberData(nameof(ReadPaths))]
	public async Task Read_ContentPastTheLimit_ThrowsAndHandsOutNoMore(string path)
	{
		using MemoryStream inner = new([1, 2, 3, 4, 5, 6, 7, 8]);
		using CappedStream stream = new(inner, 4);
		using MemoryStream read = new();

		await Assert.ThrowsAsync<IOException>(() => ReadToEndAsync(stream, path, read)).ConfigureAwait(true);

		Assert.True(stream.LimitExceeded);
		Assert.InRange(read.Length, 0, 4);
		Assert.Throws<IOException>(() => stream.ReadByte());
	}

	/// <summary>Verifies that a limit of zero admits empty content only.</summary>
	[Fact]
	public void ReadAndWrite_WithALimitOfZero_AdmitNoByte()
	{
		using MemoryStream empty = new();
		using CappedStream emptyStream = new(empty, 0);
		using MemoryStream full = new([1]);
		using CappedStream fullStream = new(full, 0);

		Assert.Equal(-1, emptyStream.ReadByte());
		emptyStream.Write([]);
		Assert.Throws<IOException>(() => emptyStream.WriteByte(1));
		Assert.Throws<IOException>(() => fullStream.ReadByte());
	}

	/// <summary>Verifies that the largest limit does not overflow the probe for the end of the content.</summary>
	[Fact]
	public void Read_WithTheLargestLimit_Reads()
	{
		using MemoryStream inner = new([1, 2]);
		using CappedStream stream = new(inner, long.MaxValue);
		byte[] buffer = new byte[8];

		Assert.Equal(2, stream.Read(buffer));
	}

	/// <summary>Verifies that the stream follows the direction of its inner stream and never seeks.</summary>
	[Fact]
	public void Capabilities_FollowTheInnerStreamAndDoNotSeek()
	{
		using MemoryStream inner = new([1, 2], writable: false);
		using CappedStream stream = new(inner, 4);

		Assert.True(stream.CanRead);
		Assert.False(stream.CanWrite);
		Assert.False(stream.CanSeek);
		Assert.Throws<NotSupportedException>(() => stream.Length);
		Assert.Throws<NotSupportedException>(() => stream.Position);
		Assert.Throws<NotSupportedException>(() => stream.Position = 0);
		Assert.Throws<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
		Assert.Throws<NotSupportedException>(() => stream.SetLength(0));
		Assert.Throws<NotSupportedException>(() => stream.WriteByte(1));
	}

	/// <summary>Verifies that disposing closes the inner stream unless it was asked to leave it open.</summary>
	/// <param name="leaveOpen">Whether the inner stream is left open.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Dispose_ClosesTheInnerStreamUnlessLeftOpen(bool leaveOpen)
	{
		using MemoryStream inner = new();
		using MemoryStream innerAsync = new();

		new CappedStream(inner, 1, leaveOpen).Dispose();
		await new CappedStream(innerAsync, 1, leaveOpen).DisposeAsync().ConfigureAwait(true);

		Assert.Equal(leaveOpen, inner.CanRead);
		Assert.Equal(leaveOpen, innerAsync.CanRead);
	}

	/// <summary>Verifies the guards of the constructor.</summary>
	[Fact]
	public void Constructor_BadArgument_Throws()
	{
		Assert.Throws<ArgumentNullException>(() => new CappedStream(null!, 1));
		using MemoryStream inner = new();
		Assert.Throws<ArgumentOutOfRangeException>(() => new CappedStream(inner, -1));
	}

	private static async Task WriteAsync(Stream stream, string path, byte[] content)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		switch (path)
		{
			case "array":
				stream.Write(content, 0, content.Length);
				break;
			case "span":
				stream.Write(content.AsSpan());
				break;
			case "byte":
				foreach (byte value in content)
				{
					stream.WriteByte(value);
				}

				break;
			case "arrayAsync":
#pragma warning disable CA1835 // The array overload is the path under test.
				await stream.WriteAsync(content, 0, content.Length, cancellationToken).ConfigureAwait(false);
#pragma warning restore CA1835
				break;
			case "memoryAsync":
				await stream.WriteAsync(content.AsMemory(), cancellationToken).ConfigureAwait(false);
				break;
			default:
				await Task.Factory.FromAsync(stream.BeginWrite, stream.EndWrite, content, 0, content.Length, state: null).ConfigureAwait(false);
				break;
		}
	}

	private static async Task ReadToEndAsync(Stream stream, string path, MemoryStream read)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		if (path == "copy")
		{
			stream.CopyTo(read, 3);
			return;
		}

		if (path == "copyAsync")
		{
			await stream.CopyToAsync(read, 3, cancellationToken).ConfigureAwait(false);
			return;
		}

		byte[] buffer = new byte[3];
		while (true)
		{
			int count;
			switch (path)
			{
				case "array":
					count = stream.Read(buffer, 0, buffer.Length);
					break;
				case "span":
					count = stream.Read(buffer.AsSpan());
					break;
				case "byte":
					int value = stream.ReadByte();
					count = value < 0 ? 0 : 1;
					buffer[0] = (byte)value;
					break;
				case "arrayAsync":
#pragma warning disable CA1835 // The array overload is the path under test.
					count = await stream.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false);
#pragma warning restore CA1835
					break;
				case "memoryAsync":
					count = await stream.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
					break;
				default:
					count = await Task.Factory.FromAsync(stream.BeginRead, stream.EndRead, buffer, 0, buffer.Length, state: null).ConfigureAwait(false);
					break;
			}

			if (count == 0)
			{
				return;
			}

			read.Write(buffer, 0, count);
		}
	}
}
