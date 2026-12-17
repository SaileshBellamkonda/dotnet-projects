// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

public sealed partial class FaultInjectingTransportTests
{
	/// <summary>
	/// Verifies that a reader and a writer that overlap do not corrupt the text that is held back: while one task writes a faulted line many times, another waits for data, reads and advances the clock, and the device itself says something at the same time (text that the
	/// wrapped transport makes readable between writes, which the writer and the reader both take); when all are done every character has been read exactly once. Without the lock that guards the queue and the flags the two callers enqueue and dequeue on the same queue at once,
	/// and text is lost or doubled, or a call throws.
	/// </summary>
	[Fact(Timeout = 60_000)]
	public async Task ReaderAndWriter_ThatOverlap_ReadEveryHeldAnswerExactlyOnce()
	{
		// Arrange
		const int WRITES = 20_000;
		const int CHATTER = 20_000;
		BusyTransport inner = new();
		FaultInjectingTransport transport = new(inner, FaultPlan.Empty.Delay("w", TimeSpan.FromTicks(1)), _clock);
		StringBuilder read = new();
		bool writing = true;
		CancellationToken token = TestContext.Current.CancellationToken;

		// Act
		Task writer = Task.Run(async () =>
		{
			for (int index = 0; index < WRITES; index++)
			{
				await transport.WriteAsync("w\r", token);
			}

			Volatile.Write(ref writing, false);
		}, token);
		Task reader = Task.Run(async () =>
		{
			while (Volatile.Read(ref writing))
			{
				_ = await transport.WaitForDataAsync(TimeSpan.Zero, token);
				_ = read.Append(transport.ReadAvailable());
				_clock.Advance(TimeSpan.FromTicks(1));
			}
		}, token);
		Task device = Task.Run(() =>
		{
			for (int index = 0; index < CHATTER; index++)
			{
				inner.Emit("y");
			}
		}, token);
		await Task.WhenAll(writer, reader, device);
		_clock.Advance(TimeSpan.FromTicks(1));
		_ = read.Append(transport.ReadAvailable());

		// Assert
		string text = read.ToString();
		Assert.Equal((WRITES, CHATTER, WRITES + CHATTER), (text.Count(static character => character == 'x'), text.Count(static character => character == 'y'), text.Length));
	}

	// A wrapped transport that is safe to write to and read from at the same time: each write makes one character readable, and the device can say more at any moment.
	private sealed class BusyTransport : IDeviceTransport
	{
		private readonly Lock _gate = new();

		private string _readable = string.Empty;

		public bool IsAlive => true;

		public void Emit(string text)
		{
			lock (_gate)
			{
				_readable += text;
			}
		}

		public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
		{
			lock (_gate)
			{
				_readable += "x";
			}

			return ValueTask.CompletedTask;
		}

		public string ReadAvailable()
		{
			lock (_gate)
			{
				string text = _readable;
				_readable = string.Empty;
				return text;
			}
		}

		public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	// A wrapped transport that has nothing to read until it is waited on: the text arrives during the wait.
	private sealed class ArrivingTransport : IDeviceTransport
	{
		private string _readable = string.Empty;

		public bool IsAlive => true;

		public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public string ReadAvailable()
		{
			string text = _readable;
			_readable = string.Empty;
			return text;
		}

		public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
		{
			_readable = "arrived";
			return ValueTask.FromResult(true);
		}

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
