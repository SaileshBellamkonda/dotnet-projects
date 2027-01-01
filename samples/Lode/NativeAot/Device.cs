// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Lode.Sample.NativeAot;

/// <summary>
/// The protocols that a device offers. A flags enum is written as a list of names.
/// </summary>
[Flags]
internal enum Protocols
{
	/// <summary>No protocol.</summary>
	None = 0,

	/// <summary>Secure shell.</summary>
	Ssh = 1,

	/// <summary>Simple Network Management Protocol.</summary>
	Snmp = 2,

	/// <summary>NETCONF.</summary>
	NetConf = 4,
}

/// <summary>
/// A network device, made of the kinds of value that need more than a string or a number.
/// </summary>
/// <param name="Name">The host name.</param>
/// <param name="Address">The management address.</param>
/// <param name="Listener">The address and port of the agent.</param>
/// <param name="Subnet">The subnet of the device.</param>
/// <param name="Protocols">The protocols that the device offers.</param>
/// <param name="Firmware">The firmware version.</param>
/// <param name="Vlans">The configured VLANs.</param>
/// <param name="Roles">What the device is used for.</param>
/// <param name="Counters">Counters by name.</param>
/// <param name="Location">The site and the rack.</param>
/// <param name="Uptime">The time since the last start.</param>
internal sealed record Device(
	string Name,
	IPAddress Address,
	IPEndPoint Listener,
	IPNetwork Subnet,
	Protocols Protocols,
	Version Firmware,
	HashSet<int> Vlans,
	List<string> Roles,
	Dictionary<string, long> Counters,
	(string Site, int Rack) Location,
	TimeSpan Uptime);

/// <summary>
/// The Lode metadata of the sample, written by the source generator at build time, so that nothing is found by reflection.
/// </summary>
[LodeSerializable(typeof(Device))]
internal sealed partial class DeviceContext : LodeSerializerContext;
