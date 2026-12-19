// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; these are its contract scenarios.

namespace GoldBull.NetTiller.Testing.Contracts;

public static partial class DeviceChannelProviderContractScenarios
{
	private const int BUFFER_LIMIT = 1024;

	private static async Task CapabilitiesAsync(IDeviceChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		DeviceChannelCapabilities first = harness.Provider.Capabilities;
		DeviceChannelCapabilities second = harness.Provider.Capabilities;

		ContractCheck.Equal(first, second, "Capabilities read twice");
		ContractCheck.True(first.MaxConcurrentChannels >= 1, "MaxConcurrentChannels is positive.");
		await Task.CompletedTask.ConfigureAwait(false);
	}

	private static async Task BufferLimitAsync(IDeviceChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		IDeviceChannel channel = await OpenAsync(harness, AnyKind(harness), DeviceChannelContractRemote.Flood, cancellationToken, BUFFER_LIMIT).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable scope = channel.ConfigureAwait(false);

		_ = await ContractCheck.ThrowsWithinAsync<DeviceOutputLimitExceededException>(
			async () =>
			{
				byte[] buffer = new byte[64];
				long total = 0;
				int read;

				// A provider that keeps to the limit fails a read long before the whole flood is through.
				while (total < 32 * BUFFER_LIMIT && (read = await channel.Stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
				{
					total += read;
				}
			},
			_bound,
			"reading a channel that received more than its limit",
			cancellationToken).ConfigureAwait(false);
	}

	private static async Task BudgetAsync(IDeviceChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		List<IDeviceChannel> channels = await FillAsync(harness, cancellationToken).ConfigureAwait(false);
		DeviceChannelRequest request = harness.Request(AnyKind(harness), DeviceChannelContractRemote.Hold);
		long sent = harness.BytesSent;

		_ = await ContractCheck.ThrowsWithinAsync<DeviceBusyException>(
			async () => channels.Add(await harness.Provider.OpenAsync(request, cancellationToken).ConfigureAwait(false)),
			_bound,
			"opening a channel beyond the budget",
			cancellationToken).ConfigureAwait(false);
		ContractCheck.Equal(sent, harness.BytesSent, "the bytes that reached the network for a refused opening");

		foreach (IDeviceChannel channel in channels)
		{
			_ = await DisposeChannelAsync(channel, "disposing a channel", cancellationToken).ConfigureAwait(false);
		}
	}

	private static async Task UnsupportedAsync(IDeviceChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		DeviceChannelKind[] unsupported = [.. _kinds.Where(kind => !Supports(harness, kind))];
		ContractCheck.Requires(unsupported.Length > 0, "The provider supports every kind of channel.");

		foreach (DeviceChannelKind kind in unsupported)
		{
			DeviceChannelRequest request = new() { Kind = kind, Value = "unsupported.example.test:1" };
			long sent = harness.BytesSent;

			_ = await ContractCheck.ThrowsWithinAsync<DeviceUnsupportedException>(
				async () => await (await harness.Provider.OpenAsync(request, cancellationToken).ConfigureAwait(false)).DisposeAsync().ConfigureAwait(false),
				_bound,
				$"opening a {kind} channel, which the provider does not support",
				cancellationToken).ConfigureAwait(false);
			ContractCheck.Equal(sent, harness.BytesSent, "the bytes that reached the network for a refused opening");
		}
	}

	private static async Task DisposeAsync(IDeviceChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		for (int round = 1; round <= 2; round++)
		{
			foreach (IDeviceChannel channel in await FillAsync(harness, cancellationToken).ConfigureAwait(false))
			{
				_ = await DisposeChannelAsync(channel, "DisposeAsync of an open channel", cancellationToken).ConfigureAwait(false);
				_ = await DisposeChannelAsync(channel, "a second DisposeAsync", cancellationToken).ConfigureAwait(false);
			}
		}
	}
}
