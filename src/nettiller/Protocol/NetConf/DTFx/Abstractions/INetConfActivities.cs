// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core;

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx;

/// <summary>
/// Defines the Durable Task activities of the NETCONF pack over one device (RFC 6241 over TLS, RFC 7589).
/// </summary>
/// <remarks>
/// <para>
/// Every activity is versioned and named in the <c>NetConf</c> pack. An activity takes one request and returns one result. A failure carries a closed code in its reason (<c>[NT:Code]</c>), which <c>NetTillerFailure.TryParseReason</c> reads.
/// An activity runs a whole transaction in one session: no lock is taken in one activity and released in another. An activity that can change the device carries <c>[NT:Rollback=Unknown]</c> when it fails after the request was sent.
/// </para>
/// <para>
/// <b>Delivering an activity again.</b> Durable Task delivers an activity at least once. <c>NetConf/GetCapabilities</c>, <c>NetConf/Get</c>, <c>NetConf/GetConfig</c> and <c>NetConf/DiscardChanges</c> are safe to repeat.
/// The others are safe only as far as the remarks of their requests say.
/// </para>
/// </remarks>
public interface INetConfActivities
{
	/// <summary>Reads the capabilities and the data models of the device.</summary>
	/// <param name="request">The request.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the outcome.</returns>
	[Activity(Name = NetConfActivityConstants.ACTIVITY_NETCONF_GET_CAPABILITIES_NAME, Version = NetConfActivityConstants.ACTIVITY_NETCONF_GET_CAPABILITIES_VERSION)]
	Task<NetConfGetCapabilitiesActivityResultV1> GetCapabilitiesAsync(NetConfGetCapabilitiesActivityRequestV1 request);

	/// <summary>Reads the running configuration and the state data.</summary>
	/// <param name="request">The request.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the outcome.</returns>
	[Activity(Name = NetConfActivityConstants.ACTIVITY_NETCONF_GET_NAME, Version = NetConfActivityConstants.ACTIVITY_NETCONF_GET_VERSION)]
	Task<NetConfGetActivityResultV1> GetAsync(NetConfGetActivityRequestV1 request);

	/// <summary>Reads a configuration datastore.</summary>
	/// <param name="request">The request.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the outcome.</returns>
	[Activity(Name = NetConfActivityConstants.ACTIVITY_NETCONF_GET_CONFIG_NAME, Version = NetConfActivityConstants.ACTIVITY_NETCONF_GET_CONFIG_VERSION)]
	Task<NetConfGetConfigActivityResultV1> GetConfigAsync(NetConfGetConfigActivityRequestV1 request);

	/// <summary>Changes a datastore as one transaction in one session.</summary>
	/// <param name="request">The request.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the outcome.</returns>
	[Activity(Name = NetConfActivityConstants.ACTIVITY_NETCONF_APPLY_CHANGE_NAME, Version = NetConfActivityConstants.ACTIVITY_NETCONF_APPLY_CHANGE_VERSION)]
	Task<NetConfApplyChangeActivityResultV1> ApplyChangeAsync(NetConfApplyChangeActivityRequestV1 request);

	/// <summary>Changes the candidate datastore with a commit that the device reverts unless it is confirmed.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">The task context of the delivery, which the worker supplies; a caller leaves it <see langword="null"/>. The persist token is derived from its execution.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the outcome.</returns>
	[Activity(Name = NetConfActivityConstants.ACTIVITY_NETCONF_APPLY_CONFIRMED_NAME, Version = NetConfActivityConstants.ACTIVITY_NETCONF_APPLY_CONFIRMED_VERSION)]
	Task<NetConfApplyConfirmedActivityResultV1> ApplyConfirmedAsync(NetConfApplyConfirmedActivityRequestV1 request, TaskContext? context = null);

	/// <summary>Confirms a confirmed commit.</summary>
	/// <param name="request">The request.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the outcome.</returns>
	[Activity(Name = NetConfActivityConstants.ACTIVITY_NETCONF_CONFIRM_COMMIT_NAME, Version = NetConfActivityConstants.ACTIVITY_NETCONF_CONFIRM_COMMIT_VERSION)]
	Task<NetConfConfirmCommitActivityResultV1> ConfirmCommitAsync(NetConfConfirmCommitActivityRequestV1 request);

	/// <summary>Cancels a pending confirmed commit, so that the device reverts at once.</summary>
	/// <param name="request">The request.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the outcome.</returns>
	[Activity(Name = NetConfActivityConstants.ACTIVITY_NETCONF_CANCEL_COMMIT_NAME, Version = NetConfActivityConstants.ACTIVITY_NETCONF_CANCEL_COMMIT_VERSION)]
	Task<NetConfCancelCommitActivityResultV1> CancelCommitAsync(NetConfCancelCommitActivityRequestV1 request);

	/// <summary>Resets the candidate datastore to the running configuration.</summary>
	/// <param name="request">The request.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the outcome.</returns>
	[Activity(Name = NetConfActivityConstants.ACTIVITY_NETCONF_DISCARD_CHANGES_NAME, Version = NetConfActivityConstants.ACTIVITY_NETCONF_DISCARD_CHANGES_VERSION)]
	Task<NetConfDiscardChangesActivityResultV1> DiscardChangesAsync(NetConfDiscardChangesActivityRequestV1 request);
}
