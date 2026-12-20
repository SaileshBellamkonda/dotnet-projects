// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.Workflow;

/// <summary>
/// Defines the workflow steps of the RESTCONF pack: typed access to the YANG-modelled data of a network device over HTTPS, as RFC 8040 defines it.
/// </summary>
/// <remarks>
/// <para>
/// The steps are contributed by a package outside NetTiller, through the facade of <c>NetTiller.Workflow.Steps</c>: a failure is raised as a <see cref="StepFailureException"/> whose message starts with <c>[NT:&lt;Code&gt;]</c> (see
/// <see cref="DeviceErrorCodes"/> and <see cref="NetTillerFailure"/>), and the <see cref="CancellationToken"/> observes a lost lease or a worker shutdown, not a deadline: the deadline of a step is the step timeout of the credential domain.
/// A request that the step finds unusable (a path with a query, a body that is not a well-formed document, a body over <see cref="RestConfStepConstants.MAX_BODY_LENGTH"/>) fails with <c>[NT:Unsupported]</c> before the device is contacted.
/// </para>
/// <para>
/// A refusal of the device keeps its meaning in the code: 401 is <c>AuthFailed</c>, 403 is <c>AuthorizationDenied</c>, a request that the device cannot accept (400, 404 on a write, 409, 412, 422) is <c>ConfigRejected</c>, a busy device is
/// <c>DeviceBusy</c>, and an answer that breaks the rules of the protocol is <c>ProtocolError</c>. A step that can change the device carries <c>[NT:Rollback=Unknown]</c> when it fails after the request was sent.
/// </para>
/// <para>
/// <b>Delivering a step again.</b> The engine can deliver a step more than once. <c>RestConf/Get</c>, <c>RestConf/GetCapabilities</c>, <c>RestConf/Put</c> and <c>RestConf/Patch</c> (the plain merge) leave the device in the same state when
/// they run again, and so does <c>RestConf/Delete</c>, whose second run finds the resource gone (<see cref="RestConfDeleteStepRequestV1.IgnoreMissing"/> makes that a success). <c>RestConf/Post</c> does not: a second run fails on a device that
/// kept the child. A workflow that needs a create that survives a repeat reads the resource with <c>RestConf/Get</c> and replaces it with <c>RestConf/Put</c>.
/// </para>
/// <para>
/// When the steps are registered with a service key, the runtime step name is prefixed with that key, and the keyed registration decides which configured credentials a workflow reaches.
/// </para>
/// </remarks>
public interface IRestConfSteps
{
	/// <summary>
	/// Sends a <c>GET</c> request that reads a data resource or the datastore of the device.
	/// </summary>
	/// <param name="request">The path to read and the optional override of the connection target.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the answer of the device; a resource that does not exist is an answer (<see cref="RestConfGetStepResultV1.Found"/> is <see langword="false"/>), not a failure.</returns>
	[Step(Name = RestConfStepConstants.STEP_GET_NAME, Version = RestConfStepConstants.STEP_GET_VERSION)]
	Task<RestConfGetStepResultV1> GetAsync(RestConfGetStepRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Sends a <c>PUT</c> request that creates or replaces a data resource.
	/// </summary>
	/// <param name="request">The path, the data to write and the optional override of the connection target.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the answer of the device, or the plan of a dry run.</returns>
	[Step(Name = RestConfStepConstants.STEP_PUT_NAME, Version = RestConfStepConstants.STEP_PUT_VERSION)]
	Task<RestConfPutStepResultV1> PutAsync(RestConfPutStepRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Sends a <c>PATCH</c> request that merges data into a data resource.
	/// </summary>
	/// <param name="request">The path, the data to merge and the optional override of the connection target.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the answer of the device, or the plan of a dry run.</returns>
	[Step(Name = RestConfStepConstants.STEP_PATCH_NAME, Version = RestConfStepConstants.STEP_PATCH_VERSION)]
	Task<RestConfPatchStepResultV1> PatchAsync(RestConfPatchStepRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Sends a <c>POST</c> request that creates a child resource.
	/// </summary>
	/// <param name="request">The parent path, the data of the child and the optional override of the connection target.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the answer of the device, or the plan of a dry run.</returns>
	[Step(Name = RestConfStepConstants.STEP_POST_NAME, Version = RestConfStepConstants.STEP_POST_VERSION)]
	Task<RestConfPostStepResultV1> PostAsync(RestConfPostStepRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Sends a <c>DELETE</c> request that deletes a data resource.
	/// </summary>
	/// <param name="request">The path to delete and the optional override of the connection target.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the answer of the device, or the plan of a dry run.</returns>
	[Step(Name = RestConfStepConstants.STEP_DELETE_NAME, Version = RestConfStepConstants.STEP_DELETE_VERSION)]
	Task<RestConfDeleteStepResultV1> DeleteAsync(RestConfDeleteStepRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the capabilities and the YANG modules of the device.
	/// </summary>
	/// <param name="request">The optional override of the connection target.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns what the device says it supports, scrubbed and bounded.</returns>
	[Step(Name = RestConfStepConstants.STEP_GET_CAPABILITIES_NAME, Version = RestConfStepConstants.STEP_GET_CAPABILITIES_VERSION)]
	Task<RestConfGetCapabilitiesStepResultV1> GetCapabilitiesAsync(RestConfGetCapabilitiesStepRequestV1 request, CancellationToken cancellationToken = default);
}
