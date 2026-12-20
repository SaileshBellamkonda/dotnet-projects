// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Calls the RESTCONF server of a device. Each call runs as a governed operation of the credential domain.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 8040 sections 3 and 4.</para>
/// <para>
/// A cancellation that follows the send of a write or of an operation leaves the state of the device unknown: the device may have carried the request out. A dry run sends nothing and returns a response with
/// <see cref="RestConfResponse.StatusCode"/> 0 and only <see cref="RestConfResponse.PlannedText"/>.
/// </para>
/// <para>
/// A status that is no success fails the call with the exception of Core that says what it means (RFC 8040 section 7): 401 <see cref="DeviceAuthenticationException"/>, 403
/// <see cref="DeviceAuthorizationException"/>, 400, 404 on a write, 409, 412 and 422 <see cref="DeviceConfigException"/>, 405, 406, 415 and 501 <see cref="DeviceUnsupportedException"/>, 413, or
/// 400 with the tag <c>too-big</c>, <see cref="DeviceOutputLimitExceededException"/>, 429, 503 or 409 with only <c>in-use</c> and <c>lock-denied</c> <see cref="DeviceBusyException"/>, another
/// 5xx a <see cref="NetTillerException"/> of no narrower kind, and every other status, a redirect among them, <see cref="DeviceProtocolException"/>. A 4xx reports
/// <see cref="DeviceStateImpact.None"/>. The message holds the status, the error tags and the node names of the error paths;
/// <see cref="RestConfExceptionExtensions.GetRestConfErrors(Exception)"/> returns the errors that the device reported, with the secrets of the call masked.
/// </para>
/// <para>The verb <see cref="RestConfBuilderExtensions.UseRestConfProtocol(INetTillerBuilder, Action{RestConfOptions}?)"/> registers one client for its credential domain.</para>
/// </remarks>
public interface IRestConfClient
{
	/// <summary>Reads a data resource or the datastore.</summary>
	/// <param name="target">The device.</param>
	/// <param name="request">What to ask for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>
	/// RFC 8040 section 4.3. A status 404 is an answer with <see cref="RestConfResponse.Found"/> <see langword="false"/>. Apart from 200 and 204, every other status fails the call as the interface describes.
	/// The path of the root resource is <see cref="RestConfOptions.RootPath"/>, or else is asked for at <c>/.well-known/host-meta</c> when the device is connected.
	/// </remarks>
	Task<RestConfResponse> GetAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default);

	/// <summary>Reads a data resource or the datastore, over a held lease.</summary>
	/// <param name="lease">A lease that <see cref="OpenAsync"/> of this client returned.</param>
	/// <param name="request">What to ask for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <exception cref="ArgumentException">The lease is not one of this client.</exception>
	/// <remarks>As <see cref="GetAsync(DeviceTarget, RestConfRequest, CancellationToken)"/>, on the connection and in the slot of the lease.</remarks>
	Task<RestConfResponse> GetAsync(DeviceEndpointLease lease, RestConfRequest request, CancellationToken cancellationToken = default);

	/// <summary>Creates or replaces a data resource.</summary>
	/// <param name="target">The device.</param>
	/// <param name="request">What to ask for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>RFC 8040 section 4.5. Every 2xx status is a success, since the device carried the request out; the body of one that cannot be read is left out. Another status fails the call as the interface describes. The request is sent once.</remarks>
	Task<RestConfResponse> PutAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default);

	/// <summary>Creates or replaces a data resource, over a held lease.</summary>
	/// <param name="lease">A lease that <see cref="OpenAsync"/> of this client returned.</param>
	/// <param name="request">What to ask for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <exception cref="ArgumentException">The lease is not one of this client.</exception>
	/// <remarks>As <see cref="PutAsync(DeviceTarget, RestConfRequest, CancellationToken)"/>, on the connection and in the slot of the lease.</remarks>
	Task<RestConfResponse> PutAsync(DeviceEndpointLease lease, RestConfRequest request, CancellationToken cancellationToken = default);

	/// <summary>Merges data into a data resource (the plain patch).</summary>
	/// <param name="target">The device.</param>
	/// <param name="request">What to ask for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>RFC 8040 section 4.6.1. Every 2xx status is a success, since the device carried the request out; the body of one that cannot be read is left out. Another status fails the call as the interface describes. The request is sent once.</remarks>
	Task<RestConfResponse> PatchAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default);

	/// <summary>Merges data into a data resource, over a held lease.</summary>
	/// <param name="lease">A lease that <see cref="OpenAsync"/> of this client returned.</param>
	/// <param name="request">What to ask for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <exception cref="ArgumentException">The lease is not one of this client.</exception>
	/// <remarks>As <see cref="PatchAsync(DeviceTarget, RestConfRequest, CancellationToken)"/>, on the connection and in the slot of the lease.</remarks>
	Task<RestConfResponse> PatchAsync(DeviceEndpointLease lease, RestConfRequest request, CancellationToken cancellationToken = default);

	/// <summary>Applies the edits of a YANG Patch (RFC 8072 section 2), all or none.</summary>
	/// <param name="target">The device.</param>
	/// <param name="request">What to ask for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>
	/// Every 2xx status is a success, unless its <c>yang-patch-status</c> names errors. A status with errors fails with a <see cref="RestConfPatchException"/>; an HTTP error without a status fails as the other writes do. A status with errors also fails as its HTTP status says when that is not a refused configuration, such as a busy device or a 5xx. The request holds from 1 to 64 edits with unique identifiers, and is sent once. A 4xx status with errors reports <see cref="DeviceStateImpact.None"/>, which rests on the device applying a patch atomically (RFC 8072 section 3).
	/// </remarks>
	Task<RestConfResponse> PatchEditsAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default);

	/// <summary>Applies the edits of a YANG Patch, over a held lease.</summary>
	/// <param name="lease">A lease that <see cref="OpenAsync"/> of this client returned.</param>
	/// <param name="request">What to ask for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <exception cref="ArgumentException">The lease is not one of this client.</exception>
	/// <remarks>As <see cref="PatchEditsAsync(DeviceTarget, RestConfRequest, CancellationToken)"/>, on the connection and in the slot of the lease.</remarks>
	Task<RestConfResponse> PatchEditsAsync(DeviceEndpointLease lease, RestConfRequest request, CancellationToken cancellationToken = default);

	/// <summary>Creates a child resource.</summary>
	/// <param name="target">The device.</param>
	/// <param name="request">What to ask for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>RFC 8040 section 4.4.1. Every 2xx status is a success, since the device carried the request out; the body of one that cannot be read is left out. Another status fails the call as the interface describes. The request is sent once.</remarks>
	Task<RestConfResponse> PostAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default);

	/// <summary>Creates a child resource, over a held lease.</summary>
	/// <param name="lease">A lease that <see cref="OpenAsync"/> of this client returned.</param>
	/// <param name="request">What to ask for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <exception cref="ArgumentException">The lease is not one of this client.</exception>
	/// <remarks>As <see cref="PostAsync(DeviceTarget, RestConfRequest, CancellationToken)"/>, on the connection and in the slot of the lease.</remarks>
	Task<RestConfResponse> PostAsync(DeviceEndpointLease lease, RestConfRequest request, CancellationToken cancellationToken = default);

	/// <summary>Invokes an operation of the device.</summary>
	/// <param name="target">The device.</param>
	/// <param name="request">What to ask for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>
	/// RFC 8040 sections 3.6 and 4.4.2. The body is the input of the operation as the specification wraps it: <c>module:input</c> in JSON, <c>input</c> in XML. Every 2xx status is a success; an output that cannot be read fails the call, and another status fails it as the interface describes. The request is sent once.
	/// </remarks>
	Task<RestConfResponse> InvokeOperationAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default);

	/// <summary>Invokes an operation of the device, over a held lease.</summary>
	/// <param name="lease">A lease that <see cref="OpenAsync"/> of this client returned.</param>
	/// <param name="request">What to ask for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <exception cref="ArgumentException">The lease is not one of this client.</exception>
	/// <remarks>As <see cref="InvokeOperationAsync(DeviceTarget, RestConfRequest, CancellationToken)"/>, on the connection and in the slot of the lease.</remarks>
	Task<RestConfResponse> InvokeOperationAsync(DeviceEndpointLease lease, RestConfRequest request, CancellationToken cancellationToken = default);

	/// <summary>Deletes a data resource.</summary>
	/// <param name="target">The device.</param>
	/// <param name="request">What to ask for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <remarks>RFC 8040 section 4.7. Every 2xx status is a success, since the device carried the request out; the body of one that cannot be read is left out. Another status fails the call as the interface describes. The request is sent once.</remarks>
	Task<RestConfResponse> DeleteAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default);

	/// <summary>Deletes a data resource, over a held lease.</summary>
	/// <param name="lease">A lease that <see cref="OpenAsync"/> of this client returned.</param>
	/// <param name="request">What to ask for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer of the device.</returns>
	/// <exception cref="ArgumentException">The lease is not one of this client.</exception>
	/// <remarks>As <see cref="DeleteAsync(DeviceTarget, RestConfRequest, CancellationToken)"/>, on the connection and in the slot of the lease.</remarks>
	Task<RestConfResponse> DeleteAsync(DeviceEndpointLease lease, RestConfRequest request, CancellationToken cancellationToken = default);

	/// <summary>Reads the capabilities and the YANG modules of a device.</summary>
	/// <param name="target">The device.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the capabilities.</returns>
	Task<RestConfCapabilities> GetCapabilitiesAsync(DeviceTarget target, CancellationToken cancellationToken = default);

	/// <summary>Tests that the device answers over RESTCONF; a failure is returned as data.</summary>
	/// <param name="target">The device.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result of the test.</returns>
	Task<DeviceProbeResult> ProbeAsync(DeviceTarget target, CancellationToken cancellationToken = default);

	/// <summary>Proposes the device type from the YANG modules of the device.</summary>
	/// <param name="target">The device.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the detection result.</returns>
	/// <remarks>
	/// The YANG modules of the device are looked up in <see cref="RestConfOptions.DetectionModules"/>; a device with no module of the table is <c>endpoint_only</c>. A device whose library cannot be read gives a result
	/// without a match; a refusal by governance, a failed authentication and a server certificate that is not trusted are thrown.
	/// </remarks>
	Task<DeviceTypeDetectionResult> DetectDeviceTypeAsync(DeviceTarget target, CancellationToken cancellationToken = default);

	/// <summary>Takes a lease on the RESTCONF endpoint of a device and holds it for a batch of requests.</summary>
	/// <param name="target">The device.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the held lease, which the caller disposes.</returns>
	/// <remarks>The connect step reads the capabilities and the YANG modules into <see cref="DeviceEndpointLease.Info"/>. A part that the device refuses or answers unreadably is left out, and <c>Attributes["restconf-root"]</c> holds the path of the root resource. The lease holds one slot of the device until it is disposed; a call that takes a target claims a slot of its own.</remarks>
	Task<DeviceEndpointLease> OpenAsync(DeviceTarget target, CancellationToken cancellationToken = default);
}
