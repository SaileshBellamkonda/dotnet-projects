// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.DTFx.Activities.Ssh.Internal;

namespace GoldBull.DTFx.Activities.Ssh;

/// <summary>
/// Tests of <see cref="BoundedOutputReader"/>: the text it keeps, the truncation flag and that it reads the stream to its end.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BoundedOutputReaderTests
{
	/// <summary>
	/// Verifies the kept text and the flag for output below, at and above the limit, and without a limit.
	/// </summary>
	/// <param name="text">The output of the command.</param>
	/// <param name="maxLength">The limit.</param>
	/// <param name="expected">The kept text.</param>
	/// <param name="truncated">Whether text was dropped.</param>
	[Theory]
	[InlineData("abc", 5, "abc", false)]
	[InlineData("abcde", 5, "abcde", false)]
	[InlineData("abcdef", 5, "abcde", true)]
	[InlineData("abcdef", 0, "abcdef", false)]
	[InlineData("abcdef", -1, "abcdef", false)]
	[InlineData("", 5, null, false)]
	public async Task ReadAsync_KeepsTheStartOfTheOutput(string text, int maxLength, string? expected, bool truncated)
	{
		// Arrange
		using MemoryStream stream = new(Encoding.UTF8.GetBytes(text));

		// Act
		(string? value, bool wasTruncated) = await BoundedOutputReader.ReadAsync(stream, Encoding.UTF8, maxLength, discard: false);

		// Assert
		Assert.Equal(expected, value);
		Assert.Equal(truncated, wasTruncated);
	}

	/// <summary>
	/// Verifies that a character of several bytes at the limit is decoded whole when its bytes arrive one at a time, and that the limit counts characters.
	/// </summary>
	[Fact]
	public async Task ReadAsync_MultibyteCharacterAtTheLimit_IsKeptWhole()
	{
		// Arrange
		using TrickleStream stream = new(Encoding.UTF8.GetBytes("ab\u20accd"), chunk: 1);

		// Act
		(string? value, bool truncated) = await BoundedOutputReader.ReadAsync(stream, Encoding.UTF8, 3, discard: false);

		// Assert
		Assert.Equal("ab\u20ac", value);
		Assert.True(truncated);
		Assert.True(stream.CanRead);
	}

	/// <summary>
	/// Verifies that a character outside the Basic Multilingual Plane that straddles the limit is left out, so the text never ends on half of a
	/// surrogate pair, however its bytes arrive.
	/// </summary>
	/// <param name="chunk">The number of bytes each read returns at most.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(64)]
	public async Task ReadAsync_SurrogatePairStraddlingTheLimit_IsLeftOut(int chunk)
	{
		// Arrange
		using TrickleStream stream = new(Encoding.UTF8.GetBytes("ab\U0001F600cd"), chunk);

		// Act
		(string? value, bool truncated) = await BoundedOutputReader.ReadAsync(stream, Encoding.UTF8, 3, discard: false);

		// Assert
		Assert.Equal("ab", value);
		Assert.True(truncated);
	}

	/// <summary>
	/// Verifies that output far larger than the limit is read to its end while only the limit is kept.
	/// </summary>
	/// <param name="discard">Whether the output is dropped altogether.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ReadAsync_OutputLargerThanTheLimit_IsReadToItsEnd(bool discard)
	{
		// Arrange
		byte[] block = Encoding.UTF8.GetBytes(new string('x', 4_000_000));
		using TrickleStream stream = new(block, chunk: 32_768);

		// Act
		(string? value, bool truncated) = await BoundedOutputReader.ReadAsync(stream, Encoding.UTF8, 10, discard);

		// Assert
		Assert.Equal(discard ? null : "xxxxxxxxxx", value);
		Assert.Equal(!discard, truncated);
		Assert.Equal(0, stream.Remaining);
	}

	private sealed class TrickleStream(byte[] content, int chunk) : MemoryStream(content, writable: false)
	{
		public long Remaining => Length - Position;

		public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, chunk));

		public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(buffer.Length, chunk)]);
	}
}
