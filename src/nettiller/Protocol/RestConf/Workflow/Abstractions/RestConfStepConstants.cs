// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.Workflow;

/// <summary>
/// The names, versions and limits of the workflow steps of the RESTCONF pack, for a client that starts a workflow without referencing the implementation.
/// </summary>
/// <remarks>
/// <para>
/// The name and version constants are the values of the <c>[Step]</c> attributes of <see cref="IRestConfSteps"/>; a name never carries the service key. A behavior change ships as a new version constant next to the old one, never by editing a
/// released version. When the steps are registered for a credential domain with a service key, the runtime name is prefixed with that key, for example <c>lab/RestConf/Get</c>.
/// </para>
/// <para>
/// What each step does to the device, which the step layer declares when it runs the step: <c>RestConf/Get</c> and <c>RestConf/GetCapabilities</c> only read, so they do not change the device and a failure carries no rollback token;
/// <c>RestConf/Put</c>, <c>RestConf/Patch</c>, <c>RestConf/Post</c> and <c>RestConf/Delete</c> can change the device, so a failure after the request was sent carries <c>[NT:Rollback=Unknown]</c>. A dry run sends nothing, but its step is
/// still declared as one that changes the device.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class RestConfStepConstants
{
	/// <summary>The name of the step that reads a data resource or the datastore: the pack name, a slash and the operation.</summary>
	public const string STEP_GET_NAME = "RestConf/Get";

	/// <summary>The version of the read step.</summary>
	public const string STEP_GET_VERSION = "V1";

	/// <summary>The name of the step that creates or replaces a data resource.</summary>
	public const string STEP_PUT_NAME = "RestConf/Put";

	/// <summary>The version of the replace step.</summary>
	public const string STEP_PUT_VERSION = "V1";

	/// <summary>The name of the step that merges data into a data resource.</summary>
	public const string STEP_PATCH_NAME = "RestConf/Patch";

	/// <summary>The version of the merge step.</summary>
	public const string STEP_PATCH_VERSION = "V1";

	/// <summary>The name of the step that creates a child resource.</summary>
	public const string STEP_POST_NAME = "RestConf/Post";

	/// <summary>The version of the create step.</summary>
	public const string STEP_POST_VERSION = "V1";

	/// <summary>The name of the step that deletes a data resource.</summary>
	public const string STEP_DELETE_NAME = "RestConf/Delete";

	/// <summary>The version of the delete step.</summary>
	public const string STEP_DELETE_VERSION = "V1";

	/// <summary>The name of the step that reads the capabilities and the YANG modules of the device.</summary>
	public const string STEP_GET_CAPABILITIES_NAME = "RestConf/GetCapabilities";

	/// <summary>The version of the capabilities step.</summary>
	public const string STEP_GET_CAPABILITIES_VERSION = "V1";

	/// <summary>The largest length, in characters, of the body of a write request. A longer body is refused before anything is sent, because a request is kept verbatim in the workflow history.</summary>
	public const int MAX_BODY_LENGTH = 262_144;
}
