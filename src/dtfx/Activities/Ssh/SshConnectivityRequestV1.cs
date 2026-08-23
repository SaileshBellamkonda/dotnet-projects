// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh;

/// <summary>
/// Represents a request to probe SSH connectivity to a host without executing a command.
/// </summary>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target.</param>
/// <remarks>
/// A transport-level failure (DNS resolution, connection refused, authentication rejection, host key mismatch) is
/// reported as a non-throwing result via <see cref="SshConnectivityResultV1.Connected"/>, since a connectivity
/// probe is a branch input for the orchestration rather than a workflow failure. A configuration error (missing
/// host, username, or credentials) still throws, because that indicates a defect in the deployment rather than a
/// property of the remote host.
/// </remarks>
/// <seealso cref="SshConnectivityResultV1"/>
public record SshConnectivityRequestV1(SshConnectionOverrideV1? Connection = null) : BaseInput;
