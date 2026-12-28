// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>A configuration datastore of a device.</summary>
/// <remarks>Specification: RFC 6241 sections 5.1, 8.3 and 8.7.</remarks>
public enum NetConfDatastore
{
	/// <summary>The running configuration, which every device has.</summary>
	Running = 0,

	/// <summary>The candidate configuration, of a device with the <c>:candidate</c> capability.</summary>
	Candidate = 1,

	/// <summary>The startup configuration, of a device with the <c>:startup</c> capability.</summary>
	Startup = 2,
}

/// <summary>The names of the datastores on the wire.</summary>
internal static class NetConfDatastoreNames
{
	/// <summary>Gets the name of the element of a datastore.</summary>
	internal static string ElementName(this NetConfDatastore datastore) => datastore switch
	{
		NetConfDatastore.Running => "running",
		NetConfDatastore.Candidate => "candidate",
		NetConfDatastore.Startup => "startup",
		_ => throw new ArgumentOutOfRangeException(nameof(datastore), datastore, "The value is no datastore."),
	};
}
