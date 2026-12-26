// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Utils.Processes;

/// <summary>
/// Tests what <see cref="ProcessRunner"/> does with a pipe that does not answer or that fails. The pipe of the tests behaves
/// as the one of a program on Windows does, a buffered file stream over a synchronous handle: a pending read or write does
/// not observe a token, and disposing the stream waits for it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Closing the pipe is what the code under test does.")]
[SuppressMessage("Reliability", "CA2025:Do not pass IDisposable instances into unawaited tasks", Justification = "The task is awaited before the test ends, and the pipe is closed by the code under test.")]
public sealed class ProcessPipeTests
{
	// Only a hang reaches it.
	private static readonly TimeSpan _deadline = TimeSpan.FromSeconds(10);

	/// <summary>Verifies that a read that is given up ends the reading at once and leaves the pipe to be closed when it ends.</summary>
	[Fact]
	public async Task ReadToEndAsync_AbandonedReadThatStaysPending_ReturnsAndClosesThePipeLater()
	{
		using CancellationTokenSource abandon = new();
		HeldStream pipe = new();
		ProcessTextOutput output = new(maxLength: 10);
		Task reading = output.ReadToEndAsync(pipe, static () => Assert.Fail("The program must not be stopped."), abandon.Token);

		await abandon.CancelAsync().ConfigureAwait(true);
		await reading.WaitAsync(_deadline, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(output.Truncated);
		Assert.False(pipe.Closed.IsCompleted);
		pipe.Release();
		await pipe.Closed.WaitAsync(_deadline, TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	/// <summary>Verifies the same for an input that the program does not take.</summary>
	[Fact]
	public async Task FeedAsync_AbandonedWriteThatStaysPending_ReturnsAndClosesThePipeLater()
	{
		using CancellationTokenSource abandon = new();
		HeldStream pipe = new();
		Task feeding = ProcessPipe.FeedAsync(pipe, [1, 2, 3], abandon.Token);

		await abandon.CancelAsync().ConfigureAwait(true);
		await feeding.WaitAsync(_deadline, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.False(pipe.Closed.IsCompleted);
		pipe.Release();
		await pipe.Closed.WaitAsync(_deadline, TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	/// <summary>Verifies that a pipe that fails keeps what was read and marks the output as incomplete.</summary>
	[Fact]
	public async Task ReadToEndAsync_PipeThatFails_MarksTheOutput()
	{
		ProcessTextOutput output = new(maxLength: 10);

		await output.ReadToEndAsync(new FailingStream("abc"), static () => Assert.Fail("The program must not be stopped."), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal("abc", output.Text);
		Assert.True(output.Truncated);
	}

	private sealed class HeldStream : MemoryStream
	{
		private readonly TaskCompletionSource _operation = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task Closed => _closed.Task;

		public void Release() => _operation.TrySetResult();

		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
			=> new(_operation.Task.ContinueWith(static _ => 0, TaskScheduler.Default));

		public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
			=> new(_operation.Task);

		public override async ValueTask DisposeAsync()
		{
			await _operation.Task.ConfigureAwait(false);
			await base.DisposeAsync().ConfigureAwait(false);
		}

		protected override void Dispose(bool disposing)
		{
			_ = _closed.TrySetResult();
			base.Dispose(disposing);
		}
	}

	// Gives its content once and fails on the next read.
	private sealed class FailingStream(string content) : MemoryStream(Encoding.UTF8.GetBytes(content))
	{
		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
			=> Position < Length
				? base.ReadAsync(buffer, cancellationToken)
				: ValueTask.FromException<int>(new IOException("The pipe failed."));
	}
}
