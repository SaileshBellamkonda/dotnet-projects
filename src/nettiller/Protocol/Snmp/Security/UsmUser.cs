// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>A user and its secrets. It is no record, so that no generated text holds a password.</summary>
/// <param name="name">The user name, 1 to 32 octets.</param>
/// <param name="authProtocol">The authentication protocol.</param>
/// <param name="authPassword">The authentication password, as UTF-8.</param>
/// <param name="privProtocol">The privacy protocol.</param>
/// <param name="privPassword">The privacy password, as UTF-8.</param>
[DebuggerDisplay("UsmUser")]
internal sealed class UsmUser(
	string name,
	SnmpAuthProtocol authProtocol = SnmpAuthProtocol.None,
	ReadOnlyMemory<byte> authPassword = default,
	SnmpPrivProtocol privProtocol = SnmpPrivProtocol.None,
	ReadOnlyMemory<byte> privPassword = default)
{
	public string Name { get; } = name;

	public SnmpAuthProtocol AuthProtocol { get; } = authProtocol;

	public ReadOnlyMemory<byte> AuthPassword { get; } = authPassword;

	public SnmpPrivProtocol PrivProtocol { get; } = privProtocol;

	public ReadOnlyMemory<byte> PrivPassword { get; } = privPassword;
}
