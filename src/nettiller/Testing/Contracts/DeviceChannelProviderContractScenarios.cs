// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; these are its contract scenarios.

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>The scenarios every <see cref="IDeviceChannelProvider"/> must pass, free of any test framework.</summary>
/// <remarks>
/// <para>
/// They check the contract as <see cref="IDeviceChannelProvider"/> and <see cref="IDeviceChannel"/> document it: the streams, half-close, cancellation, the
/// buffer limit, the channel budget, the kinds that are refused, disposal, the loss of the connection and the end of a command. Every call is bounded, so a
/// provider that hangs fails the scenario with a message. A scenario that the provider cannot run is reported as not applicable.
/// </para>
/// </remarks>
[Experimental("GBNP0005", Message = "The neutral channel contract is experimental: it has no consumer yet and may change in a minor release.")]
public static partial class DeviceChannelProviderContractScenarios
{
	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(10);

	private static readonly DeviceChannelKind[] _kinds = [DeviceChannelKind.Command, DeviceChannelKind.Forward, DeviceChannelKind.Service];

	/// <summary>Lists the scenarios of the channel provider contract.</summary>
	/// <value>The scenarios.</value>
	public static IReadOnlyList<ContractScenario<IDeviceChannelProviderContractHarness>> All { get; } =
	[
		new("Capabilities_AreStableAcrossCalls", "The capabilities of a provider do not change and name a positive number of channels.", CapabilitiesAsync),
		new("Open_Command_ReturnsADuplexChannel", "A command channel reads and writes, and keeps the kind it was opened as.", OpenCommandAsync),
		new("Read_AtTheRemoteEnd_ReturnsZero", "A read returns zero bytes when the remote side has ended its stream, and does so again.", RemoteEndAsync),
		new("CompleteWriting_HalfCloses_AndTheReaderStillReads", "Completing the writing ends one direction only; calling it twice is harmless and writing afterwards fails.", HalfCloseAsync),
		new("Cancel_DuringARead_ReturnsWithinTheBound", "A read that is cancelled ends with a cancellation within a bounded time.", CancelReadAsync),
		new("MaxBufferedBytes_Exceeded_ThrowsOutputLimitExceeded", "A channel whose unread data passes the limit of its request fails the read with DeviceOutputLimitExceededException.", BufferLimitAsync),
		new("Open_PastTheBudget_ThrowsDeviceBusy_BeforeTouchingTheNetwork", "An opening beyond the budget fails at once with DeviceBusyException and sends nothing.", BudgetAsync),
		new("Open_UnsupportedKind_ThrowsUnsupported_WithoutNetworkAccess", "A kind the provider does not support fails with DeviceUnsupportedException and sends nothing.", UnsupportedAsync),
		new("Dispose_IsBoundedAndNeverThrows_AndFreesTheBudget", "Disposing a channel, also twice, is bounded, does not throw and frees its place in the budget.", DisposeAsync),
		new("ConnectionLoss_FailsReadsAndWritesWithDeviceConnection", "A channel of a lost connection fails reads and writes with DeviceConnectionException.", ConnectionLossAsync),
		new("Command_Exit_ReportsStatusOrSignal", "The end of a command reports its exit status.", ExitAsync),
		new("ErrorStream_IsPresentOnlyForCommand", "A command channel has an error stream and no other kind has one.", ErrorStreamAsync),
	];

	/// <summary>Finds a scenario by its name.</summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>The scenario.</returns>
	/// <exception cref="ArgumentException">There is no scenario of that name.</exception>
	public static ContractScenario<IDeviceChannelProviderContractHarness> Find(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		return All.FirstOrDefault(scenario => string.Equals(scenario.Name, name, StringComparison.Ordinal))
			?? throw new ArgumentException($"There is no channel provider contract scenario named '{name}'.", nameof(name));
	}

	private static bool Supports(IDeviceChannelProviderContractHarness harness, DeviceChannelKind kind) => kind switch
	{
		DeviceChannelKind.Command => harness.Provider.Capabilities.SupportsCommand,
		DeviceChannelKind.Service => harness.Provider.Capabilities.SupportsService,
		_ => harness.Provider.Capabilities.SupportsForward,
	};

	// The kind that the scenarios about every channel use: the first one the provider supports.
	private static DeviceChannelKind AnyKind(IDeviceChannelProviderContractHarness harness)
	{
		foreach (DeviceChannelKind kind in _kinds)
		{
			if (Supports(harness, kind))
			{
				return kind;
			}
		}

		throw ContractCheck.NotApplicable("The provider supports no kind of channel.");
	}

	private static void RequireCommand(IDeviceChannelProviderContractHarness harness) =>
		ContractCheck.Requires(harness.Provider.Capabilities.SupportsCommand, "The provider has no command channels.");

	private static int Room(IDeviceChannelProviderContractHarness harness)
	{
		int room = harness.Provider.Capabilities.MaxConcurrentChannels - harness.Capabilities.ReservedChannels;
		ContractCheck.Requires(room >= 1, "The connection has no room for a channel of its own.");
		return room;
	}

	// Waits for a call, bounded. Whatever the provider throws is a violation; a cancellation of the run stays a cancellation.
	private static async Task<T> BoundedAsync<T>(Func<Task<T>> call, string subject, CancellationToken cancellationToken)
	{
		try
		{
			return await ContractCheck.CompletesWithinAsync(call(), _bound, subject, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception failure) when (failure is not (ContractViolationException or ContractNotApplicableException or OperationCanceledException))
		{
			throw new ContractViolationException($"{subject}: {failure.GetType().Name} was thrown.", failure);
		}
	}

	private static Task<bool> BoundedAsync(Func<Task> call, string subject, CancellationToken cancellationToken) =>
		BoundedAsync(
			async () =>
			{
				await call().ConfigureAwait(false);
				return true;
			},
			subject,
			cancellationToken);

	private static Task<IDeviceChannel> OpenAsync(
		IDeviceChannelProviderContractHarness harness, DeviceChannelKind kind, DeviceChannelContractRemote remote, CancellationToken cancellationToken, int? maxBufferedBytes = null)
	{
		DeviceChannelRequest request = harness.Request(kind, remote) with { MaxBufferedBytes = maxBufferedBytes };
		return BoundedAsync(() => harness.Provider.OpenAsync(request, cancellationToken).AsTask(), $"opening a {kind} channel", cancellationToken);
	}

	private static Task<int> ReadAsync(Stream stream, byte[] buffer, string subject, CancellationToken cancellationToken) =>
		BoundedAsync(() => stream.ReadAsync(buffer, cancellationToken).AsTask(), subject, cancellationToken);

	private static async Task<string> ReadToEndAsync(Stream stream, string subject, CancellationToken cancellationToken)
	{
		using MemoryStream received = new();
		byte[] buffer = new byte[256];
		int read;
		while ((read = await ReadAsync(stream, buffer, subject, cancellationToken).ConfigureAwait(false)) > 0)
		{
			await received.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
			ContractCheck.True(received.Length <= 4096, $"{subject}: the stream did not end.");
		}

		return Encoding.UTF8.GetString(received.ToArray());
	}

	private static Task<bool> WriteAsync(Stream stream, string text, string subject, CancellationToken cancellationToken) =>
		BoundedAsync(() => stream.WriteAsync(Encoding.UTF8.GetBytes(text), cancellationToken).AsTask(), subject, cancellationToken);

	private static Task<bool> DisposeChannelAsync(IDeviceChannel channel, string subject, CancellationToken cancellationToken) =>
		BoundedAsync(() => channel.DisposeAsync().AsTask(), subject, cancellationToken);

	// Fills the room of the connection with channels that stay open.
	private static async Task<List<IDeviceChannel>> FillAsync(IDeviceChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		List<IDeviceChannel> channels = [];
		DeviceChannelKind kind = AnyKind(harness);
		for (int i = Room(harness); i > 0; i--)
		{
			channels.Add(await OpenAsync(harness, kind, DeviceChannelContractRemote.Hold, cancellationToken).ConfigureAwait(false));
		}

		return channels;
	}
}
