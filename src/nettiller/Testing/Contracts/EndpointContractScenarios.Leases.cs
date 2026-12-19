// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

public static partial class EndpointContractScenarios
{
	private static async Task OpenTakesASlotAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		DeviceEndpointRequest request = harness.NewRequest(NewHost());
		DeviceEndpointLease lease = await OpenAsync(harness, request, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable scope = lease.ConfigureAwait(false);

		await RefusedAsBusyAsync(harness, request, "A second open while the first lease is held", cancellationToken).ConfigureAwait(false);
	}

	private static async Task FullGroupAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		DeviceEndpointRequest request = harness.NewRequest(NewHost());
		DeviceEndpointLease lease = await OpenAsync(harness, request, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable scope = lease.ConfigureAwait(false);
		int opened = harness.Device.ConnectionsOpened;

		await RefusedAsBusyAsync(harness, request, "An open of a full pool", cancellationToken).ConfigureAwait(false);

		ContractCheck.Equal(opened, harness.Device.ConnectionsOpened, "The connections after the busy refusal");
	}

	private static async Task DisposeReleasesAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		DeviceEndpointRequest request = harness.NewRequest(NewHost());
		DeviceEndpointLease first = await OpenAsync(harness, request, cancellationToken).ConfigureAwait(false);
		await RefusedAsBusyAsync(harness, request, "An open while the lease is held", cancellationToken).ConfigureAwait(false);

		await ContractCheck.DoesNotThrowAsync(() => first.DisposeAsync().AsTask(), "The disposal").ConfigureAwait(false);
		await ContractCheck.DoesNotThrowAsync(() => first.DisposeAsync().AsTask(), "The second disposal").ConfigureAwait(false);

		await OpenAndCloseAsync(harness.Runner, request, cancellationToken).ConfigureAwait(false);
	}

	private static async Task LostLeaseAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.CanLoseLeases, "The harness cannot cut a lease.");
		using CancellationTokenSource end = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		DeviceEndpointLease lease = await OpenAsync(harness, harness.NewRequest(NewHost()), cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable scope = lease.ConfigureAwait(false);
		Task running = harness.Runner.RunAsync<string>(
			lease,
			harness.ReadSpec,
			async (_, token) =>
			{
				started.SetResult();
				await Task.Delay(Timeout.InfiniteTimeSpan, token).ConfigureAwait(false);
				return string.Empty;
			},
			end.Token).AsTask();
		await ContractCheck.CompletesWithinAsync(started.Task, _bound, "The start of the work", cancellationToken).ConfigureAwait(false);

		await harness.LoseLeasesAsync().ConfigureAwait(false);

		try
		{
			_ = await ContractCheck.ThrowsWithinAsync<DeviceConnectionException>(() => running, _bound, "The operation of a lost lease", cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			// A runner that did not end the work is not left with it.
			await end.CancelAsync().ConfigureAwait(false);
		}
	}

	private static async Task GroupsAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		DeviceEndpointRequest request = harness.NewRequest(NewHost());
		DeviceEndpointLease own = await OpenAsync(harness, request, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable ownScope = own.ConfigureAwait(false);
		DeviceEndpointLease other = await OpenAsync(harness, request with { PoolGroup = "kit-other" }, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable otherScope = other.ConfigureAwait(false);

		DeviceEndpointRequest session = request with { PoolGroup = EndpointLeaseGroups.Session };
		DeviceEndpointLease shared = await OpenAsync(harness, session, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable sharedScope = shared.ConfigureAwait(false);

		await RefusedAsBusyAsync(harness, session, "A second lease of the session group", cancellationToken).ConfigureAwait(false);
	}

	private static async Task ReuseAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.SupportsReuse, "The protocol keeps no connection.");
		DeviceEndpointRequest request = harness.NewRequest(NewHost()) with { Reuse = true };

		await OpenAndCloseAsync(harness.Runner, request, cancellationToken).ConfigureAwait(false);
		await OpenAndCloseAsync(harness.Runner, request, cancellationToken).ConfigureAwait(false);

		ContractCheck.Equal(1, harness.Device.ConnectionsOpened, "The connections for two calls with the same credentials");
	}

	private static async Task ReuseOtherCredentialAsync(IEndpointContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.SupportsReuse, "The protocol keeps no connection.");
		DeviceEndpointRequest request = harness.NewRequest(NewHost()) with { Reuse = true };
		DeviceEndpointRequest other = request with { Target = request.Target with { Credentials = harness.OtherCredentials } };

		await OpenAndCloseAsync(harness.Runner, request, cancellationToken).ConfigureAwait(false);
		await OpenAndCloseAsync(harness.Runner, request, cancellationToken).ConfigureAwait(false);
		ContractCheck.Equal(1, harness.Device.ConnectionsOpened, "The connections for two calls with the same credentials");

		await OpenAndCloseAsync(harness.Runner, other, cancellationToken).ConfigureAwait(false);

		ContractCheck.Equal(2, harness.Device.ConnectionsOpened, "The connections after a call with other credentials");
	}
}
