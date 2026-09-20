// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Globalization;
using System.Text;

using static GoldBull.NetTiller.Testing.Contracts.TransportContractSupport;

namespace GoldBull.NetTiller.Testing.Contracts;

public static partial class TransportContractScenarios
{
	private static async Task IsAliveAfterOpenAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);

		ContractCheck.True(session.Transport.IsAlive, "IsAlive right after the transport was opened: expected true.");
	}

	private static async Task ReadAvailableWithNothingPendingReturnsEmptyAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		long start = Stopwatch.GetTimestamp();

		string first = session.Transport.ReadAvailable();
		string second = session.Transport.ReadAvailable();

		ContractCheck.Within(Stopwatch.GetElapsedTime(start), AtOnce, "two ReadAvailable calls with nothing pending");
		ContractCheck.EqualText(string.Empty, first, "the first ReadAvailable");
		ContractCheck.EqualText(string.Empty, second, "the second ReadAvailable");
	}

	private static async Task ReadAvailableDrainsAndClearsAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);

		await session.Peer.SendAsync("first ", cancellationToken).ConfigureAwait(false);
		await session.Peer.SendAsync("second ", cancellationToken).ConfigureAwait(false);
		await session.Peer.SendAsync("third", cancellationToken).ConfigureAwait(false);
		string text = await ReadAtLeastAsync(session, "first second third".Length, "the three sends", cancellationToken).ConfigureAwait(false);

		ContractCheck.EqualText("first second third", text, "the text drained by ReadAvailable");
		ContractCheck.EqualText(string.Empty, session.Transport.ReadAvailable(), "ReadAvailable after the text was drained");
		ContractCheck.False(await WaitForDataAsync(session, TimeSpan.Zero, cancellationToken).ConfigureAwait(false), "WaitForDataAsync after the text was drained: expected false.");
	}

	private static async Task ReadOutputIsDeliveredAsReceivedAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		const string output = "line one\r\nline two\n\tTabbed \u001b[31mred\u001b[0m\r\n \r\n";

		await session.Peer.SendAsync(output, cancellationToken).ConfigureAwait(false);
		string text = await ReadAtLeastAsync(session, output.Length, "the output", cancellationToken).ConfigureAwait(false);

		ContractCheck.EqualText(output, text, "the output (line feeds, tabs and escape sequences are not normalized at this layer)");
	}

	private static async Task ReadUnicodeTextIsDecodedAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		const string output = "café € \U0001F600 日本語\r\n";

		await session.Peer.SendAsync(output, cancellationToken).ConfigureAwait(false);
		string text = await ReadAtLeastAsync(session, output.Length, "the text", cancellationToken).ConfigureAwait(false);

		ContractCheck.EqualText(output, text, "the decoded text");
	}

	private static async Task ReadLargeOutputArrivesCompleteInOrderAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		const int lines = 150_000;
		StringBuilder expected = new(lines * 14);
		for (int i = 1; i <= lines; i++)
		{
			_ = expected.Append(CultureInfo.InvariantCulture, $"line {i:D7}\r\n");
		}

		string output = expected.ToString();
		Task? producer = null;
		if (harness.Capabilities.SupportsConcurrentUse)
		{
			producer = Task.Run(() => SendInPiecesAsync(session.Peer, output, cancellationToken), cancellationToken);
		}
		else
		{
			await SendInPiecesAsync(session.Peer, output, cancellationToken).ConfigureAwait(false);
		}

		string text = await ReadAtLeastAsync(session, output.Length, "the 2 MiB output", cancellationToken).ConfigureAwait(false);
		if (producer is not null)
		{
			await ContractCheck.CompletesWithinAsync(producer, Arrival, "the peer sending the output", cancellationToken).ConfigureAwait(false);
		}

		ContractCheck.EqualText(output, text, "the 2 MiB output, read as it arrives");
		ContractCheck.EqualText(string.Empty, session.Transport.ReadAvailable(), "ReadAvailable after all of the output was read");
	}

	private static async Task ReadSplitMultiByteCharactersAreReassembledAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.SupportsBinaryInput, "The transport is text-level: it has no decoder, so no character can be split.");
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		byte[] euro = Encoding.UTF8.GetBytes("€");
		byte[] emoji = Encoding.UTF8.GetBytes("\U0001F600");

		// Only the lead byte has arrived: it decodes to nothing yet, so there is nothing to wait for and nothing to read.
		await session.Peer.SendPartsAsync([euro[..1]], cancellationToken).ConfigureAwait(false);
		bool early = await WaitForDataAsync(session, TimeSpan.FromMilliseconds(300), cancellationToken).ConfigureAwait(false);
		ContractCheck.False(early, "WaitForDataAsync with only the first byte of a three-byte character received: expected false.");
		ContractCheck.EqualText(string.Empty, session.Transport.ReadAvailable(), "ReadAvailable with only the first byte of a three-byte character received");

		await session.Peer.SendPartsAsync([euro[1..2], euro[2..]], cancellationToken).ConfigureAwait(false);
		await session.Peer.SendPartsAsync([[0xC3], [0xA9]], cancellationToken).ConfigureAwait(false);
		await session.Peer.SendPartsAsync([.. emoji.Select(static b => (byte[])[b])], cancellationToken).ConfigureAwait(false);
		await session.Peer.SendPartsAsync([[(byte)'\r'], [(byte)'\n']], cancellationToken).ConfigureAwait(false);
		string text = await ReadAtLeastAsync(session, "€é\U0001F600\r\n".Length, "the characters sent in pieces", cancellationToken).ConfigureAwait(false);

		ContractCheck.EqualText("€é\U0001F600\r\n", text, "the characters sent one byte per packet");
		ContractCheck.False(text.Contains('�', StringComparison.Ordinal), "The text holds a replacement character: a character split over two reads was not reassembled.");
	}

	private static async Task ReadSplitEscapeSequenceArrivesIntactAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		string[] pieces = ["\u001b", "[", "3", "1m red ", "\u001b[0", "m\r\n"];

		foreach (string piece in pieces)
		{
			await session.Peer.SendAsync(piece, cancellationToken).ConfigureAwait(false);
			if (harness.Capabilities.WaitsInRealTime)
			{
				await Task.Delay(TimeSpan.FromMilliseconds(25), cancellationToken).ConfigureAwait(false);
			}
		}

		string expected = string.Concat(pieces);
		string text = await ReadAtLeastAsync(session, expected.Length, "the pieces of the escape sequences", cancellationToken).ConfigureAwait(false);

		ContractCheck.EqualText(expected, text, "the escape sequences received in pieces");
	}

	private static async Task ReaderAndWriterRunConcurrentlyWithoutLossAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.SupportsConcurrentUse, "The transport is driven by a single reader and writer, one operation at a time.");
		ITransportContractSession session = await OpenAsync(harness, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		const int lines = 300;
		StringBuilder replies = new();
		StringBuilder commands = new();
		for (int i = 0; i < lines; i++)
		{
			_ = replies.Append(CultureInfo.InvariantCulture, $"reply {i:D4}\r\n");
			_ = commands.Append(CultureInfo.InvariantCulture, $"command {i:D4}\n");
		}

		Task producer = Task.Run(
			async () =>
			{
				for (int i = 0; i < lines; i++)
				{
					await session.Peer.SendAsync(string.Create(CultureInfo.InvariantCulture, $"reply {i:D4}\r\n"), cancellationToken).ConfigureAwait(false);
				}
			},
			cancellationToken);
		Task writer = Task.Run(
			async () =>
			{
				for (int i = 0; i < lines; i++)
				{
					await WriteAsync(session, string.Create(CultureInfo.InvariantCulture, $"command {i:D4}\n"), cancellationToken).ConfigureAwait(false);
				}
			},
			cancellationToken);

		string text = await ReadAtLeastAsync(session, replies.Length, "the replies read while the writer writes", cancellationToken).ConfigureAwait(false);
		await ContractCheck.CompletesWithinAsync(Task.WhenAll(producer, writer), Arrival, "the peer sending and the transport writing", cancellationToken).ConfigureAwait(false);

		ContractCheck.EqualText(replies.ToString(), text, "the replies read while the writer wrote");
		await ExpectPeerReceivedAsync(harness, session, commands.ToString(), "the commands written while the reader read", cancellationToken).ConfigureAwait(false);
	}

	private static async Task SendInPiecesAsync(ITransportContractPeer peer, string output, CancellationToken cancellationToken)
	{
		const int piece = 32 * 1024;
		for (int offset = 0; offset < output.Length; offset += piece)
		{
			await peer.SendAsync(output.Substring(offset, Math.Min(piece, output.Length - offset)), cancellationToken).ConfigureAwait(false);
		}
	}
}
