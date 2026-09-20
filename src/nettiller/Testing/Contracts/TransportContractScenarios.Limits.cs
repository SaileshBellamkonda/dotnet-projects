// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using static GoldBull.NetTiller.Testing.Contracts.TransportContractSupport;

namespace GoldBull.NetTiller.Testing.Contracts;

public static partial class TransportContractScenarios
{
	private const int LIMIT_CHARS = 64 * 1024;

	private const string FLOOD_UNIT = "FLOODMARK-0123456789;";

	private static async Task OutputAtTheLimitIsDeliveredCompleteAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.BoundsBufferedOutput, "The transport does not bound the text it holds.");
		ITransportContractSession session = await OpenAsync(harness, cancellationToken, LIMIT_CHARS).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		string output = new StringBuilder().Insert(0, "0123456789abcdef", LIMIT_CHARS / 16).ToString();

		// The limit counts text that has been received and not read: a text of exactly the limit fits, and once it was read the whole limit is free again.
		for (int round = 0; round < 2; round++)
		{
			await session.Peer.SendAsync(output, cancellationToken).ConfigureAwait(false);
			string text = await ReadAtLeastAsync(session, output.Length, $"round {round + 1}: the text of exactly the limit", cancellationToken).ConfigureAwait(false);
			ContractCheck.EqualText(output, text, $"round {round + 1}: the text of exactly the limit");
		}

		ContractCheck.True(session.Transport.IsAlive, "IsAlive after text of exactly the limit was delivered twice: expected true.");
	}

	private static async Task OutputBeyondTheLimitFailsWithTheLimitAndNoOutputAsync(ITransportContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.BoundsBufferedOutput, "The transport does not bound the text it holds.");
		ITransportContractSession session = await OpenAsync(harness, cancellationToken, LIMIT_CHARS).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sessionDisposal = session.ConfigureAwait(false);
		long count = 16L * 1024 * 1024 / FLOOD_UNIT.Length;

		// Nobody reads while the device floods. When the flood has been sent, everything the transport could take is in its buffer or was discarded; the pause lets the receive path finish.
		await session.Peer.FloodAsync(FLOOD_UNIT, count, cancellationToken).ConfigureAwait(false);
		await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken).ConfigureAwait(false);
		_ = await PollAsync(() => !session.Transport.IsAlive, TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false);

		StringBuilder received = new();
		DeviceOutputLimitExceededException? failure = null;
		int idle = 0;
		long start = session.TimeProvider.GetTimestamp();
		while (failure is null && idle < 3 && session.TimeProvider.GetElapsedTime(start) < Arrival)
		{
			try
			{
				string chunk = session.Transport.ReadAvailable();
				_ = received.Append(chunk);
				if (chunk.Length == 0)
				{
					idle = await session.Transport.WaitForDataAsync(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false) ? 0 : idle + 1;
				}
			}
			catch (DeviceOutputLimitExceededException exceeded)
			{
				failure = exceeded;
			}
		}

		DeviceOutputLimitExceededException exception = failure
			?? throw ContractCheck.Fail($"A flood of 16 MiB against a limit of {LIMIT_CHARS} characters ended without a DeviceOutputLimitExceededException; {received.Length} characters were returned (output was truncated silently).");
		ContractCheck.Equal(LIMIT_CHARS, exception.Limit, "DeviceOutputLimitExceededException.Limit");
		ContractCheck.False(exception.Message.Contains("FLOODMARK", StringComparison.Ordinal), "The message of the DeviceOutputLimitExceededException holds output of the device.");
		ContractCheck.True(received.Length <= LIMIT_CHARS, $"{received.Length} characters were returned before the failure, more than the limit of {LIMIT_CHARS}.");

		string expectedPrefix = new StringBuilder().Insert(0, FLOOD_UNIT, (received.Length / FLOOD_UNIT.Length) + 1).ToString()[..received.Length];
		ContractCheck.EqualText(expectedPrefix, received.ToString(), "the text returned before the failure (it must be a gap-free prefix of what the device sent)");
		_ = ContractCheck.Throws<DeviceOutputLimitExceededException>(() => session.Transport.ReadAvailable(), "ReadAvailable after the failure (the failure is not reported once and then forgotten)");
	}
}
