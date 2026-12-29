// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Engine;

namespace GoldBull.NetTiller.Protocol.NetConf.Workflow;

/// <summary>
/// Defines the workflow steps of the NETCONF pack: typed access to the datastores of a network device over TLS, as RFC 6241 and RFC 7589 define it.
/// </summary>
/// <remarks>
/// <para>
/// The steps are contributed by a package outside NetTiller, through the facade of <c>NetTiller.Workflow.Steps</c>: a failure is raised as a <see cref="StepFailureException"/> whose message starts with <c>[NT:&lt;Code&gt;]</c> (see
/// <see cref="DeviceErrorCodes"/> and <see cref="NetTillerFailure"/>), and the <see cref="CancellationToken"/> observes a lost lease or a worker shutdown, not a deadline: the deadline of a step is the step timeout of the credential domain.
/// A request that the step finds unusable fails with <c>[NT:Unsupported]</c> before the device is contacted.
/// </para>
/// <para>
/// A step is a whole transaction in one session: no lock is taken in one step and released in another. A step that can change the device carries <c>[NT:Rollback=Unknown]</c> when it fails after the request was sent.
/// </para>
/// <para>
/// <b>Delivering a step again.</b> The engine can deliver a step more than once. <c>NetConf/GetCapabilities</c>, <c>NetConf/Get</c>, <c>NetConf/GetConfig</c> and <c>NetConf/DiscardChanges</c> are safe to repeat.
/// <c>NetConf/ApplyChange</c>, <c>NetConf/ApplyConfirmed</c>, <c>NetConf/ConfirmCommit</c> and <c>NetConf/CancelCommit</c> are safe only as far as the remarks of their requests say.
/// </para>
/// </remarks>
public interface INetConfSteps
{
	/// <summary>
	/// Reads the capabilities and the data models of the device.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the outcome.</returns>
	[Step(Name = NetConfStepConstants.STEP_NETCONF_GET_CAPABILITIES_NAME, Version = NetConfStepConstants.STEP_NETCONF_GET_CAPABILITIES_VERSION)]
	Task<NetConfGetCapabilitiesStepResultV1> GetCapabilitiesAsync(NetConfGetCapabilitiesStepRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the running configuration and the state data.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the outcome.</returns>
	[Step(Name = NetConfStepConstants.STEP_NETCONF_GET_NAME, Version = NetConfStepConstants.STEP_NETCONF_GET_VERSION)]
	Task<NetConfGetStepResultV1> GetAsync(NetConfGetStepRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads a configuration datastore.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the outcome.</returns>
	[Step(Name = NetConfStepConstants.STEP_NETCONF_GET_CONFIG_NAME, Version = NetConfStepConstants.STEP_NETCONF_GET_CONFIG_VERSION)]
	Task<NetConfGetConfigStepResultV1> GetConfigAsync(NetConfGetConfigStepRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Changes a datastore as one transaction in one session.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the outcome.</returns>
	[Step(Name = NetConfStepConstants.STEP_NETCONF_APPLY_CHANGE_NAME, Version = NetConfStepConstants.STEP_NETCONF_APPLY_CHANGE_VERSION)]
	Task<NetConfApplyChangeStepResultV1> ApplyChangeAsync(NetConfApplyChangeStepRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Changes the candidate datastore with a commit that the device reverts unless it is confirmed.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="context">The engine context of the delivery, which the worker supplies; a caller leaves it <see langword="null"/>. The persist token is derived from its execution.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the outcome.</returns>
	[Step(Name = NetConfStepConstants.STEP_NETCONF_APPLY_CONFIRMED_NAME, Version = NetConfStepConstants.STEP_NETCONF_APPLY_CONFIRMED_VERSION)]
	Task<NetConfApplyConfirmedStepResultV1> ApplyConfirmedAsync(NetConfApplyConfirmedStepRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>
	/// Confirms a confirmed commit.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the outcome.</returns>
	[Step(Name = NetConfStepConstants.STEP_NETCONF_CONFIRM_COMMIT_NAME, Version = NetConfStepConstants.STEP_NETCONF_CONFIRM_COMMIT_VERSION)]
	Task<NetConfConfirmCommitStepResultV1> ConfirmCommitAsync(NetConfConfirmCommitStepRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Cancels a pending confirmed commit, so that the device reverts at once.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the outcome.</returns>
	[Step(Name = NetConfStepConstants.STEP_NETCONF_CANCEL_COMMIT_NAME, Version = NetConfStepConstants.STEP_NETCONF_CANCEL_COMMIT_VERSION)]
	Task<NetConfCancelCommitStepResultV1> CancelCommitAsync(NetConfCancelCommitStepRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Resets the candidate datastore to the running configuration.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the outcome.</returns>
	[Step(Name = NetConfStepConstants.STEP_NETCONF_DISCARD_CHANGES_NAME, Version = NetConfStepConstants.STEP_NETCONF_DISCARD_CHANGES_VERSION)]
	Task<NetConfDiscardChangesStepResultV1> DiscardChangesAsync(NetConfDiscardChangesStepRequestV1 request, CancellationToken cancellationToken = default);
}
