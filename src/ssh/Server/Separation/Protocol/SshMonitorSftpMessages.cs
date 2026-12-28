// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Server.Accounts;

namespace GoldBull.Ssh.Server.Separation.Protocol;

// One file system operation each, in the encoding of what serves the files. The network process parses the SFTP protocol;
// what reads an operation in the server's process applies path policy, approval, quota and audit, and takes the sender as
// hostile. There is no operation that names another user.

/// <summary>One file system operation.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshMonitorSftp : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.Sftp;

	public byte[] Operation { get; set; } = [];

	public override void Serialize(SshMonitorWire wire) => Operation = wire.Bytes(Operation, SshAccountServiceLimits.MAXIMUM_REQUEST);

	public override void Erase() => CryptographicOperations.ZeroMemory(Operation);
}

/// <summary>What an operation gave.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshMonitorSftpResult : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.SftpResult;

	public byte[] Result { get; set; } = [];

	public override void Serialize(SshMonitorWire wire) => Result = wire.Bytes(Result, SshAccountServiceLimits.MAXIMUM_REPLY);

	public override void Erase() => CryptographicOperations.ZeroMemory(Result);
}
