// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>The agent an operation goes to.</summary>
/// <param name="Host">The host name or address of the agent.</param>
/// <param name="Port">The UDP port, or <see langword="null"/> for port 161.</param>
/// <param name="DeviceKey">The key that identifies the device across its addresses, or <see langword="null"/>.</param>
/// <param name="Version">The protocol version, or <see langword="null"/> for <see cref="SnmpOptions.DefaultVersion"/>.</param>
/// <param name="Credentials">The community (version 1 and 2c, as the password) or the user (version 3), or <see langword="null"/> to have them resolved for the device.</param>
public sealed record SnmpTarget(
	string Host,
	int? Port = null,
	string? DeviceKey = null,
	SnmpVersion? Version = null,
	DeviceCredentials? Credentials = null);
