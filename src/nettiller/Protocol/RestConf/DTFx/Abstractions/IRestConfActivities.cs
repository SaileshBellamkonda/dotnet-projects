// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx;

/// <summary>
/// Defines the Durable Task activities of the RESTCONF pack: typed access to the YANG-modelled data of a network device over HTTPS, as RFC 8040 defines it.
/// </summary>
/// <remarks>
/// <para>
/// The activities are contributed by a package outside NetTiller, through the facade of <c>NetTiller.DTFx.Activities</c>: a failure is raised as a <see cref="DurableTaskFailureException"/> whose reason starts with <c>[NT:&lt;Code&gt;]</c> (see
/// <see cref="DeviceErrorCodes"/> and <see cref="NetTillerFailure"/>). An activity contract takes no cancellation token: the Durable Task worker passes none, so the deadline of an activity, the activity timeout of the credential domain, is the
/// only bound on how long it runs. A request that the activity finds unusable (a path with a query, a body that is not a well-formed document, a body over <see cref="RestConfActivityConstants.MAX_BODY_LENGTH"/>) fails with <c>[NT:Unsupported]</c>
/// before the device is contacted.
/// </para>
/// <para>
/// A refusal of the device keeps its meaning in the code: 401 is <c>AuthFailed</c>, 403 is <c>AuthorizationDenied</c>, a request that the device cannot accept (400, 404 on a write, 409, 412, 422) is <c>ConfigRejected</c>, a busy device is
/// <c>DeviceBusy</c>, and an answer that breaks the rules of the protocol is <c>ProtocolError</c>. An activity that can change the device carries <c>[NT:Rollback=Unknown]</c> when it fails after the request was sent. An orchestration decides on
/// the closed code of a failure (see <see cref="NetTillerFailure"/>) and on stored results only, so that its replay takes the same path.
/// </para>
/// <para>
/// <b>Delivering an activity again.</b> The Durable Task engine can run an activity more than once, for example after a worker restart. <c>RestConf/Get</c>, <c>RestConf/GetCapabilities</c>, <c>RestConf/Put</c> and <c>RestConf/Patch</c> (the plain
/// merge) leave the device in the same state when they run again, and so does <c>RestConf/Delete</c>, whose second run finds the resource gone (<see cref="RestConfDeleteActivityRequestV1.IgnoreMissing"/> makes that a success). <c>RestConf/Post</c>
/// does not: a second run fails on a device that kept the child. An orchestration that needs a create that survives a repeat reads the resource with <c>RestConf/Get</c> and replaces it with <c>RestConf/Put</c>.
/// </para>
/// <para>
/// When the activities are registered with a service key, the runtime activity name is prefixed with that key, and the keyed registration decides which configured credentials an orchestration reaches.
/// </para>
/// </remarks>
public interface IRestConfActivities
{
	/// <summary>
	/// Sends a <c>GET</c> request that reads a data resource or the datastore of the device.
	/// </summary>
	/// <param name="request">The path to read and the optional override of the connection target.</param>
	/// <returns>A task that returns the answer of the device; a resource that does not exist is an answer (<see cref="RestConfGetActivityResultV1.Found"/> is <see langword="false"/>), not a failure.</returns>
	[Activity(Name = RestConfActivityConstants.ACT_GET_NAME, Version = RestConfActivityConstants.ACT_GET_VERSION)]
	Task<RestConfGetActivityResultV1> GetAsync(RestConfGetActivityRequestV1 request);

	/// <summary>
	/// Sends a <c>PUT</c> request that creates or replaces a data resource.
	/// </summary>
	/// <param name="request">The path, the data to write and the optional override of the connection target.</param>
	/// <returns>A task that returns the answer of the device, or the plan of a dry run.</returns>
	[Activity(Name = RestConfActivityConstants.ACT_PUT_NAME, Version = RestConfActivityConstants.ACT_PUT_VERSION)]
	Task<RestConfPutActivityResultV1> PutAsync(RestConfPutActivityRequestV1 request);

	/// <summary>
	/// Sends a <c>PATCH</c> request that merges data into a data resource.
	/// </summary>
	/// <param name="request">The path, the data to merge and the optional override of the connection target.</param>
	/// <returns>A task that returns the answer of the device, or the plan of a dry run.</returns>
	[Activity(Name = RestConfActivityConstants.ACT_PATCH_NAME, Version = RestConfActivityConstants.ACT_PATCH_VERSION)]
	Task<RestConfPatchActivityResultV1> PatchAsync(RestConfPatchActivityRequestV1 request);

	/// <summary>
	/// Sends a <c>POST</c> request that creates a child resource.
	/// </summary>
	/// <param name="request">The parent path, the data of the child and the optional override of the connection target.</param>
	/// <returns>A task that returns the answer of the device, or the plan of a dry run.</returns>
	[Activity(Name = RestConfActivityConstants.ACT_POST_NAME, Version = RestConfActivityConstants.ACT_POST_VERSION)]
	Task<RestConfPostActivityResultV1> PostAsync(RestConfPostActivityRequestV1 request);

	/// <summary>
	/// Sends a <c>DELETE</c> request that deletes a data resource.
	/// </summary>
	/// <param name="request">The path to delete and the optional override of the connection target.</param>
	/// <returns>A task that returns the answer of the device, or the plan of a dry run.</returns>
	[Activity(Name = RestConfActivityConstants.ACT_DELETE_NAME, Version = RestConfActivityConstants.ACT_DELETE_VERSION)]
	Task<RestConfDeleteActivityResultV1> DeleteAsync(RestConfDeleteActivityRequestV1 request);

	/// <summary>
	/// Reads the capabilities and the YANG modules of the device.
	/// </summary>
	/// <param name="request">The optional override of the connection target.</param>
	/// <returns>A task that returns what the device says it supports, scrubbed and bounded.</returns>
	[Activity(Name = RestConfActivityConstants.ACT_GET_CAPABILITIES_NAME, Version = RestConfActivityConstants.ACT_GET_CAPABILITIES_VERSION)]
	Task<RestConfGetCapabilitiesActivityResultV1> GetCapabilitiesAsync(RestConfGetCapabilitiesActivityRequestV1 request);
}
