// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>The operation spec of each operation of the package, which policy judges before the connection is used.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static class NetConfOperations
{
	internal const string GET = "netconf.get";

	internal const string GET_CONFIG = "netconf.get-config";

	internal const string CAPABILITIES = "netconf.capabilities";

	internal const string CLOSE_SESSION = "netconf.close-session";

	internal const string KILL_SESSION = "netconf.kill-session";

	// get has no datastore of its own; it reads the running configuration and the state.
	internal static DeviceOperationSpec Get(NetConfFilter? filter) => Read(GET, NetConfIntentText.Read("get", NetConfDatastore.Running, filter));

	internal static DeviceOperationSpec GetConfig(NetConfDatastore source, NetConfFilter? filter) => Read(GET_CONFIG, NetConfIntentText.Read("get-config", source, filter));

	internal static DeviceOperationSpec Capabilities() => Read(CAPABILITIES, "netconf capabilities");

	internal static DeviceOperationSpec CloseSession() => Read(CLOSE_SESSION, "netconf close-session");

	internal static DeviceOperationSpec KillSession() => new()
	{
		Name = KILL_SESSION,
		Access = DeviceOperationAccess.Control,
		Writes = [new() { Kind = WriteKind.Operation, Text = "netconf kill-session" }],
	};

	private static DeviceOperationSpec Read(string name, string summary) => new() { Name = name, Access = DeviceOperationAccess.Read, Summary = summary };
}
