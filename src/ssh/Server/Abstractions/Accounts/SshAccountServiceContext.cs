// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Policy;

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>What the server's process enforces with for one connection, and how it reaches the process of the account.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
/// <param name="User">The login, as the server's process holds it.</param>
/// <param name="Connection">The connection, as the server's process knows it.</param>
/// <param name="PathPolicies">The path policies of the server.</param>
/// <param name="Approver">What approves a use a policy holds.</param>
/// <param name="Audit">The audit trail of the server.</param>
/// <param name="AskAccountAsync">Gives the process of the account a request and returns its reply, which is not to be trusted.</param>
public sealed record SshAccountServiceContext(
	SshAuthenticatedUser User,
	ISshConnection Connection,
	IReadOnlyList<ISshPathPolicy> PathPolicies,
	ISshApprover Approver,
	ISshAuditRecorder Audit,
	Func<ReadOnlyMemory<byte>, CancellationToken, ValueTask<ReadOnlyMemory<byte>>> AskAccountAsync);
