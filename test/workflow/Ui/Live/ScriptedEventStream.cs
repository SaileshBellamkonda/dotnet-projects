// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Pipelines;
using System.Net.Http.Headers;

namespace GoldBull.Workflow.Ui.Live;

/// <summary>
/// An events stream a test writes by hand: the response the API answers with, whose body stays open until the test ends
/// it or breaks it, and which says when the reader let go of it.
/// </summary>
internal sealed class ScriptedEventStream
{
	/// <summary>The frame that opens every stream.</summary>
	public const string RESYNC = "event: resync\ndata: {}\n\n";

	private readonly Pipe _pipe = new();
	private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Gets a task that completes when the reader has disposed of the body, which is what closing a stream is.</summary>
	public Task Closed => _closed.Task;

	/// <summary>Gets a frame that announces a change.</summary>
	/// <param name="instanceId">The instance that changed.</param>
	/// <returns>The frame.</returns>
	public static string Change(string instanceId = "i-1")
		=> $"event: change\ndata: {{\"instanceId\":\"{instanceId}\",\"executionId\":\"e-1\",\"kind\":\"Checkpointed\"}}\n\n";

	/// <summary>Builds the response of the API, to be handed to the reader once.</summary>
	/// <returns>A <c>200</c> with <c>text/event-stream</c> whose body is what the test writes.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Ownership of the response and its content passes to the reader, which disposes of them.")]
	public HttpResponseMessage Response()
	{
		StreamContent content = new(new ObservedStream(_pipe.Reader.AsStream(), _closed));
		content.Headers.ContentType = new MediaTypeHeaderValue("text/event-stream");

		return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
	}

	/// <summary>Writes frames and flushes them, so that the reader can take them at once.</summary>
	/// <param name="frames">The frames, each ending in a blank line.</param>
	/// <returns>A task completing once the frames are written.</returns>
	public async Task SendAsync(params string[] frames)
	{
		foreach (string frame in frames)
		{
			await _pipe.Writer.WriteAsync(Encoding.UTF8.GetBytes(frame), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Ends the body as a server that stops does: the reader sees the end of the stream.</summary>
	public void End() => _pipe.Writer.Complete();

	/// <summary>Breaks the body as a lost connection does: the reader is thrown at.</summary>
	public void Break() => _pipe.Writer.Complete(new IOException("The connection was lost."));

	private sealed class ObservedStream(Stream inner, TaskCompletionSource closed) : Stream
	{
		public override bool CanRead => inner.CanRead;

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
			// Read only.
		}

		public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => inner.ReadAsync(buffer, cancellationToken);

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => inner.ReadAsync(buffer, offset, count, cancellationToken);

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				inner.Dispose();
				closed.TrySetResult();
			}

			base.Dispose(disposing);
		}

		public override async ValueTask DisposeAsync()
		{
			await inner.DisposeAsync().ConfigureAwait(false);
			closed.TrySetResult();
			await base.DisposeAsync().ConfigureAwait(false);
		}
	}
}
