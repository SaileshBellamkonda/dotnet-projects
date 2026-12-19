// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; these are its contract scenarios.

namespace GoldBull.NetTiller.Testing.Contracts;

public static partial class DeviceChannelProviderContractScenarios
{
	private static async Task OpenCommandAsync(IDeviceChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		RequireCommand(harness);
		IDeviceChannel channel = await OpenAsync(harness, DeviceChannelKind.Command, DeviceChannelContractRemote.Echo, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable scope = channel.ConfigureAwait(false);

		ContractCheck.Equal(DeviceChannelKind.Command, channel.Kind, "Kind of a command channel");
		ContractCheck.True(channel.Stream.CanRead && channel.Stream.CanWrite, "The stream of a channel reads and writes.");
		_ = await WriteAsync(channel.Stream, "ping\n", "writing to the channel", cancellationToken).ConfigureAwait(false);
		_ = await BoundedAsync(() => channel.CompleteWritingAsync(cancellationToken).AsTask(), "CompleteWritingAsync", cancellationToken).ConfigureAwait(false);
		ContractCheck.EqualText("ping\n", await ReadToEndAsync(channel.Stream, "reading the echo", cancellationToken).ConfigureAwait(false), "what the remote side sent back");
	}

	private static async Task RemoteEndAsync(IDeviceChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		IDeviceChannel channel = await OpenAsync(harness, AnyKind(harness), DeviceChannelContractRemote.Greet, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable scope = channel.ConfigureAwait(false);

		ContractCheck.EqualText("hello\n", await ReadToEndAsync(channel.Stream, "reading the greeting", cancellationToken).ConfigureAwait(false), "the greeting");
		ContractCheck.Equal(0, await ReadAsync(channel.Stream, new byte[16], "reading after the end", cancellationToken).ConfigureAwait(false), "the bytes of a read after the end");
	}

	private static async Task HalfCloseAsync(IDeviceChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		DeviceChannelKind[] kinds = [.. _kinds.Where(kind => Supports(harness, kind) && (kind != DeviceChannelKind.Forward || harness.Capabilities.ForwardSupportsHalfClose))];
		ContractCheck.Requires(kinds.Length > 0, "No kind of the provider can end one direction alone.");

		foreach (DeviceChannelKind kind in kinds)
		{
			IDeviceChannel channel = await OpenAsync(harness, kind, DeviceChannelContractRemote.Echo, cancellationToken).ConfigureAwait(false);
			await using ConfiguredAsyncDisposable scope = channel.ConfigureAwait(false);
			_ = await WriteAsync(channel.Stream, "half", $"writing to the {kind} channel", cancellationToken).ConfigureAwait(false);
			_ = await BoundedAsync(() => channel.CompleteWritingAsync(cancellationToken).AsTask(), $"CompleteWritingAsync of a {kind} channel", cancellationToken).ConfigureAwait(false);
			_ = await BoundedAsync(() => channel.CompleteWritingAsync(cancellationToken).AsTask(), $"a second CompleteWritingAsync of a {kind} channel", cancellationToken).ConfigureAwait(false);
			_ = await ContractCheck.ThrowsAnyWithinAsync(
				() => channel.Stream.WriteAsync(new byte[1], cancellationToken).AsTask(), _bound, $"writing to a {kind} channel after CompleteWritingAsync", cancellationToken).ConfigureAwait(false);
			ContractCheck.EqualText("half", await ReadToEndAsync(channel.Stream, $"reading the {kind} channel after CompleteWritingAsync", cancellationToken).ConfigureAwait(false), "what is read after the writing was completed");
		}
	}

	private static async Task CancelReadAsync(IDeviceChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		IDeviceChannel channel = await OpenAsync(harness, AnyKind(harness), DeviceChannelContractRemote.Hold, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable scope = channel.ConfigureAwait(false);
		using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

		Task<int> read = channel.Stream.ReadAsync(new byte[16], source.Token).AsTask();
		await source.CancelAsync().ConfigureAwait(false);

		_ = await ContractCheck.ThrowsWithinAsync<OperationCanceledException>(() => read, _bound, "a read that was cancelled", cancellationToken).ConfigureAwait(false);
	}

	private static async Task ConnectionLossAsync(IDeviceChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.CanLoseConnection, "The harness cannot lose the connection.");
		IDeviceChannel channel = await OpenAsync(harness, AnyKind(harness), DeviceChannelContractRemote.Hold, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable scope = channel.ConfigureAwait(false);
		Task<int> pending = channel.Stream.ReadAsync(new byte[16], cancellationToken).AsTask();

		_ = await BoundedAsync(() => harness.LoseConnectionAsync(cancellationToken).AsTask(), "losing the connection", cancellationToken).ConfigureAwait(false);

		_ = await ContractCheck.ThrowsWithinAsync<DeviceConnectionException>(() => pending, _bound, "a read that was pending when the connection was lost", cancellationToken).ConfigureAwait(false);
		_ = await ContractCheck.ThrowsWithinAsync<DeviceConnectionException>(
			() => channel.Stream.WriteAsync(new byte[1], cancellationToken).AsTask(), _bound, "writing after the connection was lost", cancellationToken).ConfigureAwait(false);
	}

	private static async Task ExitAsync(IDeviceChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		RequireCommand(harness);

		foreach ((DeviceChannelContractRemote remote, int status) in new[] { (DeviceChannelContractRemote.Greet, 0), (DeviceChannelContractRemote.Fail, 7) })
		{
			IDeviceChannel channel = await OpenAsync(harness, DeviceChannelKind.Command, remote, cancellationToken).ConfigureAwait(false);
			await using ConfiguredAsyncDisposable scope = channel.ConfigureAwait(false);
			_ = await ReadToEndAsync(channel.Stream, "reading the output of the command", cancellationToken).ConfigureAwait(false);
			DeviceChannelExit exit = await BoundedAsync(() => channel.WaitForExitAsync(cancellationToken).AsTask(), "WaitForExitAsync", cancellationToken).ConfigureAwait(false);

			ContractCheck.Equal<int?>(status, exit.Status, $"the exit status of a {remote} command");
		}
	}

	private static async Task ErrorStreamAsync(IDeviceChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		foreach (DeviceChannelKind kind in _kinds.Where(kind => Supports(harness, kind)))
		{
			IDeviceChannel channel = await OpenAsync(harness, kind, DeviceChannelContractRemote.Greet, cancellationToken).ConfigureAwait(false);
			await using ConfiguredAsyncDisposable scope = channel.ConfigureAwait(false);

			if (kind == DeviceChannelKind.Command)
			{
				Stream error = ContractCheck.NotNull(channel.ErrorStream, "ErrorStream of a command channel");
				ContractCheck.True(error.CanRead, "The error stream of a command channel is readable.");
			}
			else
			{
				ContractCheck.Null(channel.ErrorStream, $"ErrorStream of a {kind} channel");
			}
		}
	}
}
