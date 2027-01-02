// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Container;

/// <summary>The stream that keeps the end of the logs.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LogTailTests
{
	[Fact]
	public void IsWrittenToOnly()
	{
		using LogTail tail = new(8);

		Assert.True(tail.CanWrite);
		Assert.False(tail.CanRead);
		Assert.False(tail.CanSeek);
		_ = Assert.Throws<NotSupportedException>(() => tail.Length);
		_ = Assert.Throws<NotSupportedException>(() => tail.Position);
		_ = Assert.Throws<NotSupportedException>(() => tail.Position = 0);
		_ = Assert.Throws<NotSupportedException>(() => tail.Read(new byte[1], 0, 1));
		_ = Assert.Throws<NotSupportedException>(() => tail.Seek(0, SeekOrigin.Begin));
		_ = Assert.Throws<NotSupportedException>(() => tail.SetLength(0));
	}

	[Fact]
	public async Task EveryWayToWrite_KeepsTheEnd_AndMarksTheCut()
	{
		using LogTail output = new(4);
		using LogTail error = new(4);
		byte[] data = Encoding.UTF8.GetBytes("abcdefgh");

#pragma warning disable CA1835, CA1849 // The array and blocking overloads are what is tested
		await output.WriteAsync(data, 0, 3, TestContext.Current.CancellationToken);
		output.Write(data, 3, 2);
		output.Flush();
#pragma warning restore CA1835, CA1849

		ContainerLogs logs = LogTail.ToLogs(output, error);

		Assert.Equal("bcde", Encoding.UTF8.GetString(logs.Output.Tail));
		Assert.True(logs.Output.Cut);
		Assert.Empty(logs.Error.Tail);
		Assert.False(logs.Error.Cut);
	}

	// A character takes up to six bytes in the files of the engine, so far less text can make it drop the older file
	[Theory]
	[InlineData('a', false)]
	[InlineData('<', true)]
	public void CharactersTheEngineEscapes_CountTowardsItsFileSize(char character, bool cut)
	{
		using LogTail output = new(16);
		using LogTail error = new(16);
		byte[] data = new byte[2 * 1024 * 1024];
		data.AsSpan().Fill((byte)character);

		output.Write(data.AsSpan());
		error.Write("e"u8);

		ContainerLogs logs = LogTail.ToLogs(output, error);

		// The short standard error shares the files, so it can have lost its start as well
		Assert.Equal(cut, logs.Error.Cut);
	}
}
