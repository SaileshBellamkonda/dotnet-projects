// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>Tests of the operation spec of each read, which policy judges before the connection is used.</summary>
public sealed class NetConfOperationSpecTests
{
	private static readonly NetConfFilter _filter = new() { Subtree = "<system/>" };

	/// <summary>Name, access and intent of each operation.</summary>
	[Fact]
	public void EachOperation_HasItsNameAccessAndIntent()
	{
		DeviceOperationSpec[] reads =
		[
			NetConfOperations.Get(_filter),
			NetConfOperations.GetConfig(NetConfDatastore.Candidate, filter: null),
			NetConfOperations.Capabilities(),
			NetConfOperations.CloseSession(),
		];
		DeviceOperationSpec kill = NetConfOperations.KillSession();

		Assert.Equal(
			[
				("netconf.get", DeviceOperationAccess.Read, "netconf get running system"),
				("netconf.get-config", DeviceOperationAccess.Read, "netconf get-config candidate *"),
				("netconf.capabilities", DeviceOperationAccess.Read, "netconf capabilities"),
				("netconf.close-session", DeviceOperationAccess.Read, "netconf close-session"),
			],
			reads.Select(static spec => (spec.Name, spec.Access, spec.Summary!)));
		Assert.Equal(("netconf.kill-session", DeviceOperationAccess.Control, "netconf kill-session"), (kill.Name, kill.Access, Assert.Single(kill.Writes).Text));
	}
}
