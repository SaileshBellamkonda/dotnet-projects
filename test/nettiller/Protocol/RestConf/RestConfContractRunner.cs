// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0004 // the runner forwards the experimental member for streams

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The runner that a scenario of the endpoint contract holds. An operation that <see cref="RestConfContractHarness.ClientCall"/> knows as a call of the client, and an open or a probe of the client's own request
/// (<see cref="RestConfContractHarness.IsClientRequest"/>), is made by the client of the same container, which describes it itself and sends it through the runner of that container. Everything else goes to that runner as it is.
/// </summary>
/// <remarks>
/// A scenario gives the runner a spec and a work, which a public method of the client does not take. So the call of the client stands for both, and the scenario then judges what the client did: whether it asked the runner, what
/// it stated and what it sent.
/// </remarks>
/// <param name="runner">The runner of the container.</param>
/// <param name="client">The client of the container.</param>
/// <param name="harness">The harness, which knows the calls.</param>
internal sealed class RestConfContractRunner(IDeviceOperationRunner runner, IRestConfClient client, RestConfContractHarness harness) : IDeviceOperationRunner
{
	public ValueTask<DeviceEndpointLease> OpenEndpointAsync(DeviceEndpointRequest request, CancellationToken cancellationToken = default) =>
		harness.IsClientRequest(request) ? new(client.OpenAsync(request.Target, cancellationToken)) : runner.OpenEndpointAsync(request, cancellationToken);

	public ValueTask<DeviceOperationOutcome<T>> RunAsync<T>(DeviceEndpointLease lease, DeviceOperationSpec spec, Func<DeviceOperationScope, CancellationToken, ValueTask<T>> work, CancellationToken cancellationToken = default) =>
		runner.RunAsync(lease, spec, work, cancellationToken);

	public ValueTask<DeviceOperationOutcome<T>> RunAsync<T>(DeviceEndpointRequest request, DeviceOperationSpec spec, Func<DeviceOperationScope, CancellationToken, ValueTask<T>> work, CancellationToken cancellationToken = default) =>
		harness.ClientCall(request, spec, work) is { } call
			? CallAsync<T>(call, spec, cancellationToken)
			: runner.RunAsync(request, spec, work, cancellationToken);

	public ValueTask<DeviceProbeResult> ProbeAsync(DeviceEndpointRequest request, CancellationToken cancellationToken = default) =>
		harness.IsClientRequest(request) ? new(client.ProbeAsync(request.Target, cancellationToken)) : runner.ProbeAsync(request, cancellationToken);

	// RESTCONF has no streams, so no scenario calls this.
	public ValueTask<DeviceEventStream<TEvent>> OpenStreamAsync<TEvent>(
		DeviceEndpointLease lease,
		DeviceOperationSpec spec,
		Func<DeviceOperationScope, CancellationToken, ValueTask<IAsyncEnumerable<TEvent>>> open,
		DeviceStreamOptions? options = null,
		CancellationToken cancellationToken = default) =>
		runner.OpenStreamAsync(lease, spec, open, options, cancellationToken);

	// The response of the client as the outcome of the work. A response with a plan is a dry run; its planned text is replaced by that of the spec, which is what the scenario compares. The plan of the client is covered by the tests
	// of the client and of the operation specs. The status is written so that no host name can hold it by chance, because a scenario looks for the value in the audit events.
	private async ValueTask<DeviceOperationOutcome<T>> CallAsync<T>(Func<IRestConfClient, CancellationToken, Task<RestConfResponse>> call, DeviceOperationSpec spec, CancellationToken cancellationToken)
	{
		RestConfResponse response = await call(client, cancellationToken).ConfigureAwait(false);
		object outcome = response.PlannedText is null
			? new DeviceOperationOutcome<string>(Executed: true, $"status-{response.StatusCode}", PlannedText: null)
			: new DeviceOperationOutcome<string>(Executed: false, Value: null, spec.PlannedText);
		return (DeviceOperationOutcome<T>)outcome;
	}
}
