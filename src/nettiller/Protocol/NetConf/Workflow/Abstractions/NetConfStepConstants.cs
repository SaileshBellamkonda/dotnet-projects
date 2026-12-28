// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.Workflow;

/// <summary>
/// The names, versions and limits of the workflow steps of the NETCONF pack, for a client that starts a workflow without referencing the implementation.
/// </summary>
/// <remarks>
/// <para>
/// The name and version constants are the values of the <c>[Step]</c> attributes of <see cref="INetConfSteps"/>; a name never carries the service key. A behavior change ships as a new version constant next to the old one, never by editing a
/// released version. When the steps are registered for a credential domain with a service key, the runtime name is prefixed with that key, for example <c>lab/NetConf/Get</c>.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class NetConfStepConstants
{
	/// <summary>The name of the step: reads the capabilities and the data models of the device.</summary>
	public const string STEP_NETCONF_GET_CAPABILITIES_NAME = "NetConf/GetCapabilities";

	/// <summary>The version of the <c>NetConf/GetCapabilities</c> step.</summary>
	public const string STEP_NETCONF_GET_CAPABILITIES_VERSION = "V1";

	/// <summary>The name of the step: reads the running configuration and the state data.</summary>
	public const string STEP_NETCONF_GET_NAME = "NetConf/Get";

	/// <summary>The version of the <c>NetConf/Get</c> step.</summary>
	public const string STEP_NETCONF_GET_VERSION = "V1";

	/// <summary>The name of the step: reads a configuration datastore.</summary>
	public const string STEP_NETCONF_GET_CONFIG_NAME = "NetConf/GetConfig";

	/// <summary>The version of the <c>NetConf/GetConfig</c> step.</summary>
	public const string STEP_NETCONF_GET_CONFIG_VERSION = "V1";

	/// <summary>The name of the step: changes a datastore as one transaction in one session.</summary>
	public const string STEP_NETCONF_APPLY_CHANGE_NAME = "NetConf/ApplyChange";

	/// <summary>The version of the <c>NetConf/ApplyChange</c> step.</summary>
	public const string STEP_NETCONF_APPLY_CHANGE_VERSION = "V1";

	/// <summary>The name of the step: changes the candidate datastore with a commit that the device reverts unless it is confirmed.</summary>
	public const string STEP_NETCONF_APPLY_CONFIRMED_NAME = "NetConf/ApplyConfirmed";

	/// <summary>The version of the <c>NetConf/ApplyConfirmed</c> step.</summary>
	public const string STEP_NETCONF_APPLY_CONFIRMED_VERSION = "V1";

	/// <summary>The name of the step: confirms a confirmed commit.</summary>
	public const string STEP_NETCONF_CONFIRM_COMMIT_NAME = "NetConf/ConfirmCommit";

	/// <summary>The version of the <c>NetConf/ConfirmCommit</c> step.</summary>
	public const string STEP_NETCONF_CONFIRM_COMMIT_VERSION = "V1";

	/// <summary>The name of the step: cancels a pending confirmed commit.</summary>
	public const string STEP_NETCONF_CANCEL_COMMIT_NAME = "NetConf/CancelCommit";

	/// <summary>The version of the <c>NetConf/CancelCommit</c> step.</summary>
	public const string STEP_NETCONF_CANCEL_COMMIT_VERSION = "V1";

	/// <summary>The name of the step: resets the candidate datastore to the running configuration.</summary>
	public const string STEP_NETCONF_DISCARD_CHANGES_NAME = "NetConf/DiscardChanges";

	/// <summary>The version of the <c>NetConf/DiscardChanges</c> step.</summary>
	public const string STEP_NETCONF_DISCARD_CHANGES_VERSION = "V1";

	/// <summary>The largest length, in characters, of the configuration of a change. A longer one is refused before anything is sent, because a request is kept verbatim in the workflow history.</summary>
	public const int MAX_CONFIG_LENGTH = 262_144;

	/// <summary>The largest length, in characters, of a subtree filter.</summary>
	public const int MAX_FILTER_LENGTH = 65_536;

	/// <summary>The largest length of an idempotency key.</summary>
	public const int MAX_IDEMPOTENCY_KEY_LENGTH = 256;

	/// <summary>The confirm timeout, in seconds, of a confirmed commit that names none. It is short, so that a workflow that stops reverts soon.</summary>
	public const int DEFAULT_CONFIRM_TIMEOUT_SECONDS = 120;
}
