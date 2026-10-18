// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Ssh.Internal;

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// Proves <see cref="CappedMemoryStream"/>, the target of an inline download, never holds more than its limit, whichever
/// way it is written to.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CappedMemoryStreamTests
{
	/// <summary>Gets one writer for each way a stream can be written to.</summary>
	/// <value>The names of the write paths.</value>
	public static TheoryData<string> WritePaths => new("array", "span", "byte", "arrayAsync", "memoryAsync", "beginWrite");

	/// <summary>Verifies that writes up to exactly the limit are kept.</summary>
	/// <param name="path">The write path.</param>
	[Theory]
	[MemberData(nameof(WritePaths))]
	public async Task Write_UpToTheLimit_KeepsTheContent(string path)
	{
		using CappedMemoryStream stream = new(4);

		await WriteAsync(stream, path, [1, 2, 3]).ConfigureAwait(true);
		await WriteAsync(stream, path, [4]).ConfigureAwait(true);

		Assert.Equal([1, 2, 3, 4], stream.ToArray());
		Assert.False(stream.LimitExceeded);
	}

	/// <summary>Verifies that one byte past the limit throws and nothing of that write is kept.</summary>
	/// <param name="path">The write path.</param>
	[Theory]
	[MemberData(nameof(WritePaths))]
	public async Task Write_PastTheLimit_ThrowsAndKeepsNoMore(string path)
	{
		using CappedMemoryStream stream = new(4);
		await WriteAsync(stream, path, [1, 2, 3, 4]).ConfigureAwait(true);

		await Assert.ThrowsAsync<IOException>(() => WriteAsync(stream, path, [5])).ConfigureAwait(true);

		Assert.True(stream.LimitExceeded);
		Assert.Equal(4, stream.Length);
	}

	/// <summary>Verifies that a limit of zero admits an empty write only.</summary>
	[Fact]
	public void Write_WithALimitOfZero_AdmitsNoByte()
	{
		using CappedMemoryStream stream = new(0);

		stream.Write([]);

		Assert.Throws<IOException>(() => stream.WriteByte(1));
		Assert.Equal(0, stream.Length);
	}

	private static async Task WriteAsync(CappedMemoryStream stream, string path, byte[] content)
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
}
