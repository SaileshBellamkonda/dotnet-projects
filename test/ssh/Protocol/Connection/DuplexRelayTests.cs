// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>
/// The relay ends when a side fails, however close to its own look at the two directions the failure falls.
/// </summary>
/// <remarks>Specification: RFC 4254 sections 5.3 and 7.2.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DuplexRelayTests
{
	// The failure has to land between two steps of the relay, which only many relays hit.
	private const int RELAYS = 20_000;

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-FWD-042")]
	public async Task SideThatFailsAtOnce_EndsTheRelayOfASilentPeer(bool farFails)
	{
		for (int relay = 0; relay < RELAYS; relay++)
		{
			await using SilentStream quiet = new();
			await using FailingStream broken = new();
			await using Side silent = new(quiet);
			await using Side failing = new(broken);

			Task running = farFails
				? SshDuplexRelay.RelayAsync(silent, failing, Timeout.InfiniteTimeSpan, cancellationToken: TestContext.Current.CancellationToken)
				: SshDuplexRelay.RelayAsync(failing, silent, Timeout.InfiniteTimeSpan, cancellationToken: TestContext.Current.CancellationToken);

			await running.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
		}
	}

	private sealed class Side(Stream stream) : ISshDuplex
	{
		public Stream Stream => stream;

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask DisposeAsync() => stream.DisposeAsync();
	}

	// A peer that sends nothing: a read ends only when it is cancelled.
	private sealed class SilentStream : MemoryStream
	{
		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			await Task.Delay(Timeout.Infinite, cancellationToken);

			return 0;
		}
	}

	private sealed class FailingStream : MemoryStream
	{
		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
			ValueTask.FromException<int>(new IOException("The side is gone."));
	}
}
