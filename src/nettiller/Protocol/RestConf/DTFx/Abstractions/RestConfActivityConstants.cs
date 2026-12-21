// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx;

/// <summary>
/// The names, versions and limits of the Durable Task activities of the RESTCONF pack, for a client that starts an orchestration without referencing the implementation.
/// </summary>
/// <remarks>
/// <para>
/// The name and version constants are the values of the <c>[Activity]</c> attributes of <see cref="IRestConfActivities"/>; a name never carries the service key. A behavior change ships as a new version constant next to the old one, never by editing a
/// released version. When the activities are registered for a credential domain with a service key, the runtime name is prefixed with that key, for example <c>lab/RestConf/Get</c>.
/// </para>
/// <para>
/// What each activity does to the device, which the activity layer declares when it runs the activity: <c>RestConf/Get</c> and <c>RestConf/GetCapabilities</c> only read, so they do not change the device and a failure carries no rollback token;
/// <c>RestConf/Put</c>, <c>RestConf/Patch</c>, <c>RestConf/Post</c> and <c>RestConf/Delete</c> can change the device, so a failure after the request was sent carries <c>[NT:Rollback=Unknown]</c>. A dry run sends nothing, but its activity is
/// still declared as one that changes the device.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class RestConfActivityConstants
{
	/// <summary>The name of the activity that reads a data resource or the datastore: the pack name, a slash and the operation.</summary>
	public const string ACT_GET_NAME = "RestConf/Get";

	/// <summary>The version of the read activity.</summary>
	public const string ACT_GET_VERSION = "V1";

	/// <summary>The name of the activity that creates or replaces a data resource.</summary>
	public const string ACT_PUT_NAME = "RestConf/Put";

	/// <summary>The version of the replace activity.</summary>
	public const string ACT_PUT_VERSION = "V1";

	/// <summary>The name of the activity that merges data into a data resource.</summary>
	public const string ACT_PATCH_NAME = "RestConf/Patch";

	/// <summary>The version of the merge activity.</summary>
	public const string ACT_PATCH_VERSION = "V1";

	/// <summary>The name of the activity that creates a child resource.</summary>
	public const string ACT_POST_NAME = "RestConf/Post";

	/// <summary>The version of the create activity.</summary>
	public const string ACT_POST_VERSION = "V1";

	/// <summary>The name of the activity that deletes a data resource.</summary>
	public const string ACT_DELETE_NAME = "RestConf/Delete";

	/// <summary>The version of the delete activity.</summary>
	public const string ACT_DELETE_VERSION = "V1";

	/// <summary>The name of the activity that reads the capabilities and the YANG modules of the device.</summary>
	public const string ACT_GET_CAPABILITIES_NAME = "RestConf/GetCapabilities";

	/// <summary>The version of the capabilities activity.</summary>
	public const string ACT_GET_CAPABILITIES_VERSION = "V1";

	/// <summary>The largest length, in characters, of the body of a write request. A longer body is refused before anything is sent, because a request is kept verbatim in the orchestration history.</summary>
	public const int MAX_BODY_LENGTH = 262_144;
}
