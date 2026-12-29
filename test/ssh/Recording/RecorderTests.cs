// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Recording.Doubles;

namespace GoldBull.Ssh.Recording;

/// <summary>What a recording holds, and what a reader does with a damaged one.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(RecorderGroup.NAME)]
public sealed partial class RecorderTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly DirectoryInfo _folder = System.IO.Directory.CreateTempSubdirectory("recording-");
	private readonly ManualTimeProvider _time = new();

	public RecorderTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	private string Folder => _folder.FullName;

	public void Dispose()
	{
		_timeout.Dispose();
		_folder.Delete(recursive: true);
	}

	[Fact]
	[Trait("Case", "TC-REC-002")]
	public async Task Recording_HoldsTheVersionAndEveryEventWithItsTime()
	{
		await RecordStoryAsync();

		await using (Stream first = File.OpenRead(Assert.Single(PartFiles())))
		{
			SshRecordingHeader header = await SshRecordingReader.ReadHeaderAsync(first, Token);
			Assert.Equal(SshRecordingFormat.VERSION, header.Version);
			Assert.Equal("alice", header.Session.UserName);
			Assert.Equal(1, header.Part);
		}

		(List<SshRecordingFrame> frames, SshRecordingException? error) = await ReadAsync([.. PartFiles().Select(File.ReadAllBytes)]);
		Assert.Null(error);
		Assert.Equal(
			[SshRecordingFrameKind.Output, SshRecordingFrameKind.Resize, SshRecordingFrameKind.Output, SshRecordingFrameKind.ExitStatus],
			frames.Select(static frame => frame.Kind));
		Assert.Equal([TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2)], frames.Select(static frame => frame.Offset));
		Assert.Equal("one", Encoding.ASCII.GetString(frames[0].Data.Span));
		Assert.Equal((100u, 40u), (frames[1].Columns, frames[1].Rows));
		Assert.Equal("two", Encoding.ASCII.GetString(frames[2].Data.Span));
		Assert.Equal(3u, frames[3].ExitStatus);
	}

	[Fact]
	[Trait("Case", "TC-REC-003")]
	[SuppressMessage("Reliability", "CA2025:Do not pass 'IDisposable' instances into unawaited tasks", Justification = "The playback is awaited before the output is disposed.")]
	public async Task Replay_GivesTheSameBytesAfterTheSameDelays()
	{
		await RecordStoryAsync();
		List<Stream> parts = [.. PartFiles().Select(File.OpenRead)];
		using MemoryStream output = new();
		WaitedClock clock = new(_time);

		Task playing = SshRecordingPlayer.PlayAsync(parts, output, clock, Token);
		await clock.Waiting.WaitAsync(Token);
		Assert.Equal(3, output.Length);
		_time.Advance(TimeSpan.FromSeconds(2) - TimeSpan.FromMilliseconds(1));
		await Task.Delay(100, Token);
		Assert.Equal("one", Encoding.ASCII.GetString(output.ToArray()));
		_time.Advance(TimeSpan.FromMilliseconds(1));
		await playing;

		Assert.Equal("onetwo", Encoding.ASCII.GetString(output.ToArray()));

		foreach (Stream part in parts)
		{
			await part.DisposeAsync();
		}
	}

	[Theory]
	[InlineData("change")]
	[InlineData("remove")]
	[InlineData("swap")]
	[Trait("Case", "TC-REC-006")]
	public async Task DamagedFrames_AreRefusedAtTheFirstBrokenPosition(string damage)
	{
		byte[] recording = await RecordThreeOutputsAsync();
		List<(int Offset, int Length)> frames = FramesOf(recording);
		(int offset, int length) = frames[1];
		byte[] damaged = damage switch
		{
			"change" => Changed(recording, offset + 4 + 9),
			"remove" => [.. recording[..offset], .. recording[(offset + length)..]],
			_ => [.. recording[..offset], .. recording[frames[2].Offset..(frames[2].Offset + frames[2].Length)], .. recording[offset..(offset + length)], .. recording[(frames[2].Offset + frames[2].Length)..]],
		};

		(List<SshRecordingFrame> read, SshRecordingException? error) = await ReadAsync(damaged);

		Assert.Single(read);
		Assert.NotNull(error);
		Assert.Equal(SshRecordingFault.BrokenChain, error.Fault);
		Assert.Equal((1, offset), (error.Part, error.Position));
	}

	[Fact]
	[Trait("Case", "TC-REC-007")]
	public async Task UnknownVersion_IsRefusedBeforeAnyFrame()
	{
		byte[] recording = await RecordThreeOutputsAsync();
		BinaryPrimitives.WriteUInt16BigEndian(recording.AsSpan(SshRecordingFormat.MAGIC.Length), SshRecordingFormat.VERSION + 1);

		(List<SshRecordingFrame> read, SshRecordingException? error) = await ReadAsync(recording);

		Assert.Empty(read);
		Assert.Equal(SshRecordingFault.UnknownVersion, error?.Fault);
	}

	[Fact]
	[Trait("Case", "TC-REC-008")]
	public async Task CutRecording_GivesTheFramesBeforeTheCutAndThenItsPosition()
	{
		byte[] recording = await RecordThreeOutputsAsync();
		(int offset, int length) = FramesOf(recording)[2];

		(List<SshRecordingFrame> read, SshRecordingException? error) = await ReadAsync(recording[..(offset + (length / 2))]);

		Assert.Equal(2, read.Count);
		Assert.NotNull(error);
		Assert.Equal(SshRecordingFault.Truncated, error.Fault);
		Assert.Equal((1, offset), (error.Part, error.Position));

		// Cut between two frames: every frame is whole, and the missing end frame is what tells.
		int end = FramesOf(recording)[3].Offset;
		(read, error) = await ReadAsync(recording[..end]);
		Assert.Equal(3, read.Count);
		Assert.Equal(SshRecordingFault.Truncated, error?.Fault);
		Assert.Equal((1, end), (error!.Part, error.Position));
	}

	[Fact]
	[Trait("Case", "TC-REC-009")]
	public async Task LengthLargerThanTheFile_IsRefusedWithoutAllocatingIt()
	{
		byte[] recording = await RecordThreeOutputsAsync();
		int offset = FramesOf(recording)[0].Offset;
		BinaryPrimitives.WriteUInt32BigEndian(recording.AsSpan(offset), uint.MaxValue);
		long before = GC.GetTotalAllocatedBytes(precise: true);

		(List<SshRecordingFrame> read, SshRecordingException? error) = await ReadAsync(recording);

		// The recording is a few hundred bytes; 1 MiB is far above any buffer a reader needs and far below the claim.
		Assert.InRange(GC.GetTotalAllocatedBytes(precise: true) - before, 0, 1L << 20);
		Assert.Empty(read);
		Assert.NotNull(error);
		Assert.Equal(SshRecordingFault.BadLength, error.Fault);
		Assert.Equal(offset, error.Position);
	}

	[Fact]
	[Trait("Case", "TC-REC-012")]
	public async Task OutputOverTheLimit_GoesToNewPartsThatReplayJoins()
	{
		byte[] output = new byte[(5 * 1024 * 1024) / 2];
		RandomNumberGenerator.Fill(output);
		SshSessionRecorder recorder = new(Options(static options => options.MaximumPartBytes = 1024 * 1024), timeProvider: _time);

		await RecordLargeOutputAsync(recorder, output);

		List<byte[]> parts = [.. PartFiles().Select(File.ReadAllBytes)];
		Assert.Equal(3, parts.Count);
		Assert.All(parts, static part => Assert.InRange(part.Length, 1, 1024 * 1024));
		(List<SshRecordingFrame> frames, SshRecordingException? error) = await ReadAsync([.. parts]);
		Assert.Null(error);
		Assert.Equal(output, frames.SelectMany(static frame => frame.Data.ToArray()).ToArray());

		(_, error) = await ReadAsync([.. parts[..2]]);
		Assert.Equal(SshRecordingFault.Truncated, error?.Fault);
		(_, error) = await ReadAsync(parts[1], parts[2]);
		Assert.Equal((SshRecordingFault.BrokenChain, 1), (error?.Fault, error?.Part));

		// A second part of another recording does not fit.
		string[] first = PartFiles();
		await RecordLargeOutputAsync(recorder, output);
		byte[] foreign = await File.ReadAllBytesAsync(PartFiles().Except(first).Single(static name => name.EndsWith("-0002" + SshRecordingFormat.FILE_EXTENSION, StringComparison.Ordinal)), Token);
		(_, error) = await ReadAsync(parts[0], foreign, parts[2]);
		Assert.Equal((SshRecordingFault.BrokenChain, 2, 0L), (error?.Fault, error?.Part, error?.Position));
	}

	[Fact]
	[Trait("Case", "TC-REC-013")]
	public async Task DefaultPartLimit_Is100MiB()
	{
		const long LIMIT = 100 * 1024 * 1024;
		MemoryStorage storage = new(keep: false);
		SshSessionRecorder recorder = new(new SshRecordingOptions { Enabled = true, Storage = storage }, timeProvider: _time);
		byte[] chunk = new byte[1024 * 1024];

		await using (ISshSessionRecording recording = await StartAsync(recorder))
		{
			for (int index = 0; index < 100; index++)
			{
				await recording.WriteOutputAsync(chunk, Token);
			}

			await recording.WriteOutputAsync(new byte[1], Token);
		}

		Assert.Equal(2, storage.Lengths.Count);
		Assert.InRange(storage.Lengths[0], LIMIT - chunk.Length, LIMIT);
	}

	[Fact]
	[Trait("Case", "TC-REC-014")]
	public async Task Retention_KeepsARecordingThatIsStillRunning()
	{
		SshSessionRecorder recorder = new(Options(static options => options.Retention = TimeSpan.FromDays(7)), timeProvider: _time);
		await using ISshSessionRecording idle = await StartAsync(recorder);
		_time.Advance(TimeSpan.FromDays(8));

		Assert.Equal(0, await recorder.ApplyRetentionAsync(Token));
		Assert.Single(PartFiles());
	}

	[Fact]
	[Trait("Case", "TC-REC-014")]
	public async Task Retention_RemovesOnlyTheOlderRecording()
	{
		SshSessionRecorder recorder = new(Options(static options => options.Retention = TimeSpan.FromDays(7)), timeProvider: _time);
		await RecordOutputAsync(recorder, "old");
		string old = Assert.Single(PartFiles());
		_time.Advance(TimeSpan.FromDays(2));
		await RecordOutputAsync(recorder, "young");
		_time.Advance(TimeSpan.FromDays(6));

		int removed = await recorder.ApplyRetentionAsync(Token);

		Assert.Equal(1, removed);
		Assert.NotEqual(old, Assert.Single(PartFiles()));
	}

	[Fact]
	[Trait("Case", "TC-REC-014")]
	public async Task Retention_IsNotStoppedByARecordingWithAnImpossibleTime()
	{
		SshSessionRecorder recorder = new(Options(static options => options.Retention = TimeSpan.FromDays(7)), timeProvider: _time);
		await RecordOutputAsync(recorder, "damaged");
		string file = Assert.Single(PartFiles());
		byte[] recording = await File.ReadAllBytesAsync(file, Token);
		BinaryPrimitives.WriteUInt64BigEndian(recording.AsSpan(FramesOf(recording)[0].Offset + sizeof(uint) + 1), ulong.MaxValue);
		await File.WriteAllBytesAsync(file, recording, Token);
		_time.Advance(TimeSpan.FromDays(8));

		Assert.Equal(1, await recorder.ApplyRetentionAsync(Token));
		Assert.Empty(PartFiles());
	}

	private SshRecordingOptions Options(Action<SshRecordingOptions>? configure = null)
	{
		SshRecordingOptions options = new() { Enabled = true, Directory = Folder };
		configure?.Invoke(options);

		return options;
	}

	private async Task<ISshSessionRecording> StartAsync(SshSessionRecorder recorder)
	{
		ISshSessionRecording? recording = await recorder.StartAsync(
			new SshRecordingContext { ConnectionId = "connection-1", UserName = "alice", TerminalType = "xterm", Columns = 80, Rows = 24 },
			Token);
		Assert.NotNull(recording);

		return recording;
	}

	private async Task RecordOutputAsync(SshSessionRecorder recorder, params string[] outputs)
	{
		await using ISshSessionRecording recording = await StartAsync(recorder);

		foreach (string output in outputs)
		{
			await recording.WriteOutputAsync(Encoding.ASCII.GetBytes(output), Token);
		}
	}

	private async Task RecordLargeOutputAsync(SshSessionRecorder recorder, byte[] output)
	{
		await using ISshSessionRecording recording = await StartAsync(recorder);

		for (int offset = 0; offset < output.Length; offset += 64 * 1024)
		{
			await recording.WriteOutputAsync(output.AsMemory(offset, 64 * 1024), Token);
		}
	}

	// The story of the content case: output, two seconds, a resize, more output and exit status 3.
	private async Task RecordStoryAsync()
	{
		SshSessionRecorder recorder = new(Options(), timeProvider: _time);
		await using ISshSessionRecording recording = await StartAsync(recorder);
		await recording.WriteOutputAsync("one"u8.ToArray(), Token);
		_time.Advance(TimeSpan.FromSeconds(2));
		await recording.WriteResizeAsync(100, 40, Token);
		await recording.WriteOutputAsync("two"u8.ToArray(), Token);
		await recording.WriteExitStatusAsync(3, Token);
	}

	private async Task<byte[]> RecordThreeOutputsAsync()
	{
		SshSessionRecorder recorder = new(Options(), timeProvider: _time);
		await RecordOutputAsync(recorder, "first", "second", "third");

		return await File.ReadAllBytesAsync(Assert.Single(PartFiles()), Token);
	}

	private string[] PartFiles() => [.. System.IO.Directory.GetFiles(Folder, "*" + SshRecordingFormat.FILE_EXTENSION).Order(StringComparer.Ordinal)];

	private async Task<(List<SshRecordingFrame> Frames, SshRecordingException? Error)> ReadAsync(params byte[][] parts)
	{
		List<SshRecordingFrame> frames = [];
		List<Stream> streams = [.. parts.Select(static part => new MemoryStream(part))];

		try
		{
			await foreach (SshRecordingFrame frame in SshRecordingReader.ReadAsync(streams, Token))
			{
				frames.Add(frame);
			}
		}
		catch (SshRecordingException error)
		{
			return (frames, error);
		}

		return (frames, null);
	}

	// The frames of one part, found by the documented layout: header, then length, body and hash of each.
	private static List<(int Offset, int Length)> FramesOf(byte[] part)
	{
		int prefix = SshRecordingFormat.MAGIC.Length + sizeof(ushort) + sizeof(uint);
		int offset = prefix + (int)BinaryPrimitives.ReadUInt32BigEndian(part.AsSpan(prefix - sizeof(uint))) + SshRecordingFormat.HASH_LENGTH;
		List<(int, int)> frames = [];

		while (offset < part.Length)
		{
			int length = sizeof(uint) + (int)BinaryPrimitives.ReadUInt32BigEndian(part.AsSpan(offset)) + SshRecordingFormat.HASH_LENGTH;
			frames.Add((offset, length));
			offset += length;
		}

		return frames;
	}

	private static byte[] Changed(byte[] bytes, int index)
	{
		byte[] copy = [.. bytes];
		copy[index] ^= 1;

		return copy;
	}

	// Says when the player has begun to wait, so that the test does not move the clock before there is a timer.
	private sealed class WaitedClock(ManualTimeProvider clock) : TimeProvider
	{
		private readonly TaskCompletionSource _waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task Waiting => _waiting.Task;

		public override long TimestampFrequency => clock.TimestampFrequency;

		public override long GetTimestamp() => clock.GetTimestamp();

		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
		{
			ITimer timer = clock.CreateTimer(callback, state, dueTime, period);
			_waiting.TrySetResult();

			return timer;
		}
	}

	private async Task UntilAsync(Func<bool> condition)
	{
		while (!condition())
		{
			await Task.Delay(10, Token);
		}
	}
}
