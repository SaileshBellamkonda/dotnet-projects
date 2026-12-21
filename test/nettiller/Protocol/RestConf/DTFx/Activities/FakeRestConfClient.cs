// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the interface carries the overloads of the experimental endpoint lease, which a fake has to implement

using GoldBull.NetTiller.Core.Endpoints;

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities;

/// <summary>
/// An <see cref="IRestConfClient"/> for the tests of the activities: it records every call and answers from a delegate that the test sets, so a test scripts a response, a failure of the Core exception hierarchy, or a call that waits for its token.
/// </summary>
/// <remarks>
/// <para>
/// The real client is proven by the tests of the package, so no project here references that test project: the activities are tested against the interface, and what the real client does with a request (the validation of a path, the mapping of a status to an exception) is
/// stated in the script of each test, with the same exception type that the client raises. A call that the activities have no reason to make (a lease, a probe, a detection, an edit patch or an operation) fails the test.
/// </para>
/// </remarks>
internal sealed class FakeRestConfClient : IRestConfClient
{
	/// <summary>The name of a read.</summary>
	internal const string GET = "Get";

	/// <summary>The name of a replace.</summary>
	internal const string PUT = "Put";

	/// <summary>The name of a merge.</summary>
	internal const string PATCH = "Patch";

	/// <summary>The name of a create.</summary>
	internal const string POST = "Post";

	/// <summary>The name of a delete.</summary>
	internal const string DELETE = "Delete";

	private readonly List<Call> _calls = [];

	/// <summary>One call that the activities made.</summary>
	/// <param name="Verb">The method that was called.</param>
	/// <param name="Target">The target that the activity passed.</param>
	/// <param name="Request">The request, or <see langword="null"/> for the capabilities.</param>
	internal sealed record Call(string Verb, DeviceTarget Target, RestConfRequest? Request);

	/// <summary>Gets the calls in the order they were made.</summary>
	/// <value>The calls.</value>
	internal IReadOnlyList<Call> Calls => _calls;

	/// <summary>Gets or sets what answers a call of a verb that carries a request.</summary>
	/// <value>The delegate; by default a read that found nothing special: status 200, found.</value>
	internal Func<Call, CancellationToken, Task<RestConfResponse>> Handler { get; set; } = static (_, _) => Task.FromResult(new RestConfResponse { StatusCode = 200, Found = true });

	/// <summary>Gets or sets what answers the capabilities.</summary>
	/// <value>The delegate; by default no capabilities at all.</value>
	internal Func<DeviceTarget, CancellationToken, Task<RestConfCapabilities>> CapabilitiesHandler { get; set; } = static (_, _) => Task.FromResult(new RestConfCapabilities());

	/// <summary>Makes every call answer with a response.</summary>
	/// <param name="response">The response.</param>
	/// <returns>This client.</returns>
	internal FakeRestConfClient Returns(RestConfResponse response)
	{
		Handler = (_, _) => Task.FromResult(response);
		return this;
	}

	/// <summary>Makes every call fail with an exception.</summary>
	/// <param name="exception">The exception.</param>
	/// <returns>This client.</returns>
	internal FakeRestConfClient Throws(Exception exception)
	{
		Handler = (_, _) => Task.FromException<RestConfResponse>(exception);
		CapabilitiesHandler = (_, _) => Task.FromException<RestConfCapabilities>(exception);
		return this;
	}

	/// <summary>Makes every call wait until its token is cancelled, as a device that never answers does.</summary>
	/// <returns>This client.</returns>
	internal FakeRestConfClient Hangs()
	{
		Handler = async (_, token) =>
		{
			await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
			return new RestConfResponse();
		};
		CapabilitiesHandler = async (_, token) =>
		{
			await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
			return new RestConfCapabilities();
		};
		return this;
	}

	/// <inheritdoc/>
	public Task<RestConfResponse> GetAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) => Run(GET, target, request, cancellationToken);

	/// <inheritdoc/>
	public Task<RestConfResponse> PutAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) => Run(PUT, target, request, cancellationToken);

	/// <inheritdoc/>
	public Task<RestConfResponse> PatchAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) => Run(PATCH, target, request, cancellationToken);

	/// <inheritdoc/>
	public Task<RestConfResponse> PostAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) => Run(POST, target, request, cancellationToken);

	/// <inheritdoc/>
	public Task<RestConfResponse> DeleteAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) => Run(DELETE, target, request, cancellationToken);

	/// <inheritdoc/>
	public Task<RestConfCapabilities> GetCapabilitiesAsync(DeviceTarget target, CancellationToken cancellationToken = default)
	{
		_calls.Add(new Call("GetCapabilities", target, null));
		return CapabilitiesHandler(target, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<RestConfResponse> GetAsync(DeviceEndpointLease lease, RestConfRequest request, CancellationToken cancellationToken = default) => throw Unexpected();

	/// <inheritdoc/>
	public Task<RestConfResponse> PutAsync(DeviceEndpointLease lease, RestConfRequest request, CancellationToken cancellationToken = default) => throw Unexpected();

	/// <inheritdoc/>
	public Task<RestConfResponse> PatchAsync(DeviceEndpointLease lease, RestConfRequest request, CancellationToken cancellationToken = default) => throw Unexpected();

	/// <inheritdoc/>
	public Task<RestConfResponse> PatchEditsAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) => throw Unexpected();

	/// <inheritdoc/>
	public Task<RestConfResponse> PatchEditsAsync(DeviceEndpointLease lease, RestConfRequest request, CancellationToken cancellationToken = default) => throw Unexpected();

	/// <inheritdoc/>
	public Task<RestConfResponse> PostAsync(DeviceEndpointLease lease, RestConfRequest request, CancellationToken cancellationToken = default) => throw Unexpected();

	/// <inheritdoc/>
	public Task<RestConfResponse> InvokeOperationAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) => throw Unexpected();

	/// <inheritdoc/>
	public Task<RestConfResponse> InvokeOperationAsync(DeviceEndpointLease lease, RestConfRequest request, CancellationToken cancellationToken = default) => throw Unexpected();

	/// <inheritdoc/>
	public Task<RestConfResponse> DeleteAsync(DeviceEndpointLease lease, RestConfRequest request, CancellationToken cancellationToken = default) => throw Unexpected();

	/// <inheritdoc/>
	public Task<DeviceProbeResult> ProbeAsync(DeviceTarget target, CancellationToken cancellationToken = default) => throw Unexpected();

	/// <inheritdoc/>
	public Task<DeviceTypeDetectionResult> DetectDeviceTypeAsync(DeviceTarget target, CancellationToken cancellationToken = default) => throw Unexpected();

	/// <inheritdoc/>
	public Task<DeviceEndpointLease> OpenAsync(DeviceTarget target, CancellationToken cancellationToken = default) => throw Unexpected();

	private static NotSupportedException Unexpected() => new("The activities have no reason to make this call.");

	private Task<RestConfResponse> Run(string verb, DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken)
	{
		Call call = new(verb, target, request);
		_calls.Add(call);
		return Handler(call, cancellationToken);
	}
}
