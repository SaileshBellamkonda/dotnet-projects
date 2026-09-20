// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using static GoldBull.NetTiller.Testing.Contracts.TransportContractSupport;

namespace GoldBull.NetTiller.Testing.Contracts;

public static partial class TransportContractScenarios
{
	private static async Task WriteTextArrivesVerbatimAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		string[] writes = ["show version", "\n", "show run\r\n", "café € \U0001F600\n", " \t ", "\u001b[31mred\u001b[0m"];

		foreach (string write in writes)
		{
			await WriteAsync(session, write, cancellationToken).ConfigureAwait(false);
		}

		await ExpectPeerReceivedAsync(harness, session, string.Concat(writes), "the text the device received", cancellationToken).ConfigureAwait(false);
	}

	private static async Task WriteSequenceArrivesInOrderAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		StringBuilder expected = new();

		for (int i = 0; i < 50; i++)
		{
			string line = $"command {i:D3}\n";
			_ = expected.Append(line);
			await WriteAsync(session, line, cancellationToken).ConfigureAwait(false);
		}

		await ExpectPeerReceivedAsync(harness, session, expected.ToString(), "the lines the device received", cancellationToken).ConfigureAwait(false);
	}

	private static async Task WriteEmptySendsNothingAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);

		await ContractCheck.DoesNotThrowAsync(() => WriteAsync(session, string.Empty, cancellationToken), "WriteAsync(\"\")").ConfigureAwait(false);
		await WriteAsync(session, "marker\n", cancellationToken).ConfigureAwait(false);

		await ExpectPeerReceivedAsync(harness, session, "marker\n", "the text the device received after an empty write", cancellationToken).ConfigureAwait(false);
		ContractCheck.True(session.Transport.IsAlive, "IsAlive after an empty write: expected true.");
	}

	private static async Task WriteNullThrowsArgumentNullAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);

		_ = await ContractCheck.ThrowsWithinAsync<ArgumentNullException>(() => session.Transport.WriteAsync(null!, cancellationToken).AsTask(), Arrival, "WriteAsync(null)", cancellationToken).ConfigureAwait(false);
		ContractCheck.True(session.Transport.IsAlive, "IsAlive after a rejected write: expected true.");
	}

	private static async Task WriteWithACancelledTokenThrowsAndSendsNothingAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync().ConfigureAwait(false);

		_ = await ContractCheck.ThrowsWithinAsync<OperationCanceledException>(() => session.Transport.WriteAsync("never sent\n", cancelled.Token).AsTask(), Arrival, "WriteAsync with a cancelled token", cancellationToken).ConfigureAwait(false);
		await WriteAsync(session, "marker\n", cancellationToken).ConfigureAwait(false);

		await ExpectPeerReceivedAsync(harness, session, "marker\n", "the text the device received after a cancelled write", cancellationToken).ConfigureAwait(false);
	}

	private static async Task WriteLargeArrivesCompleteAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		string line = new StringBuilder().Insert(0, "abcdefg\n", 32 * 1024).ToString();

		await WriteAsync(session, line, cancellationToken).ConfigureAwait(false);

		await ExpectPeerReceivedAsync(harness, session, line, "the 256 KiB the device received", cancellationToken).ConfigureAwait(false);
	}

	private static async Task WriteConcurrentDoesNotInterleaveWithinAWriteAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.SupportsConcurrentUse, "The transport is driven by a single writer.");
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		const int writers = 8;
		const int lineLength = 16 * 1024;
		Task[] writes =
		[
			.. Enumerable.Range(0, writers).Select(index => Task.Run(
				async () => await WriteAsync(session, new string((char)('0' + index), lineLength) + "\n", cancellationToken).ConfigureAwait(false),
				cancellationToken)),
		];

		await ContractCheck.CompletesWithinAsync(Task.WhenAll(writes), Arrival, "eight concurrent writes", cancellationToken).ConfigureAwait(false);
		string lineEnd = OnTheWire(harness, "\n");
		int segmentLength = lineLength + lineEnd.Length;
		string received = await session.Peer.WaitForReceivedAsync(writers * segmentLength, Arrival, cancellationToken).ConfigureAwait(false);

		ContractCheck.Equal(writers * segmentLength, received.Length, "the number of characters the device received");
		HashSet<char> seen = [];
		for (int segment = 0; segment < writers; segment++)
		{
			string part = received.Substring(segment * segmentLength, segmentLength);
			char digit = part[0];
			ContractCheck.True(part.AsSpan(0, lineLength).IndexOfAnyExcept(digit) < 0 && part[lineLength..] == lineEnd, $"segment {segment}: the writes were interleaved, a line holds characters of more than one write.");
			ContractCheck.True(seen.Add(digit), $"segment {segment}: the write of '{digit}' arrived twice.");
		}

		ContractCheck.Equal(writers, seen.Count, "the number of distinct writes that arrived");
	}
}
