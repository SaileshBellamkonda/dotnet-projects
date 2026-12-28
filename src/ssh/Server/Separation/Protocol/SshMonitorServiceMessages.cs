// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Server.Accounts;

namespace GoldBull.Ssh.Server.Separation.Protocol;

// One request of a subsystem that the server's process carries out itself, such as a change of the login keys, in the
// encoding of its package. It names a subsystem the connection was allowed, and no user.

/// <summary>One request of a subsystem.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshMonitorService : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.Service;

	public string Subsystem { get; set; } = string.Empty;

	public byte[] Operation { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		Subsystem = wire.Text(Subsystem, SshMonitorMaximum.NAME);
		Operation = wire.Bytes(Operation, SshAccountServiceLimits.MAXIMUM_REQUEST);
	}

	public override void Erase() => CryptographicOperations.ZeroMemory(Operation);
}

/// <summary>What a request of a subsystem gave.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshMonitorServiceResult : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.ServiceResult;

	public byte[] Result { get; set; } = [];

	public override void Serialize(SshMonitorWire wire) => Result = wire.Bytes(Result, SshAccountServiceLimits.MAXIMUM_REPLY);

	public override void Erase() => CryptographicOperations.ZeroMemory(Result);
}
