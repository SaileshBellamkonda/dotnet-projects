// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Exec;

/// <summary>
/// The result of running a command inside a deployed node via <see cref="DeployedContainerLab.ExecAsync"/>.
/// </summary>
/// <remarks>
/// <para>
/// Deliberately mirrors the shape of <see cref="DotNet.Testcontainers.Containers.ExecResult"/> — the type this
/// library already consumes everywhere it execs into the helper container — rather than inventing a different
/// shape: <see cref="Stdout"/> and <see cref="Stderr"/> are the target command's own captured output, and
/// <see cref="ExitCode"/> is the target command's own exit status, nullable for the same reason
/// <see cref="DotNet.Testcontainers.Containers.ExecResult"/>'s own constructor accepts a nullable exit code.
/// </para>
/// <para>
/// <b>Wire shape CONFIRMED</b> against the real pinned <c>ghcr.io/srl-labs/clab:0.79.0</c> image, captured twice
/// (independent Docker-gated runs, identical result both times). <see cref="Runner.ContainerLabArgumentBuilder.BuildExec"/>
/// appends <c>--format json</c>, and the raw standard output it produces is a single-element dictionary keyed by
/// the target node's full container name, whose value is a single-element list of one
/// <see cref="ContainerLabExecCommandResult"/> entry — see that type's own remarks for the exact captured sample
/// and for the confirmed finding that containerlab splits <c>--cmd</c> into argv itself (no shell involved).
/// <see cref="ContainerLabExecResultParser"/> parses that envelope and this type's <see cref="Stdout"/>,
/// <see cref="Stderr"/>, and <see cref="ExitCode"/> are mapped from the single command-result entry inside it, not
/// from the raw envelope text or from <c>containerlab exec</c>'s own process exit code.
/// </para>
/// <para>
/// <see cref="ExitCode"/> is confirmed, from the same captures, to be the target command's own exit status (for
/// example <c>1</c> for <c>ls /nonexistent</c>) even when <c>containerlab exec</c>'s own process exits <c>0</c> —
/// the outer process exit code reflects only whether the exec mechanism itself succeeded (node found, topology
/// parsed), not whether the target command succeeded. See <see cref="DeployedContainerLab.ExecAsync"/>'s own
/// remarks for why a non-zero <see cref="ExitCode"/> here therefore does not raise an exception the way a failed
/// <c>deploy</c>/<c>destroy</c>/<c>inspect</c> does.
/// </para>
/// </remarks>
/// <seealso cref="DeployedContainerLab"/>
/// <seealso cref="Runner.ContainerLabArgumentBuilder"/>
/// <seealso cref="ContainerLabExecCommandResult"/>
/// <seealso cref="ContainerLabExecResultParser"/>
public sealed record ContainerLabExecResult
{
	/// <summary>Gets the target command's own standard output.</summary>
	/// <value>The captured standard output text, extracted from the command-result entry of <c>containerlab exec --format json</c>'s envelope.</value>
	public required string Stdout { get; init; }

	/// <summary>Gets the target command's own standard error.</summary>
	/// <value>The captured standard error text, or an empty string when nothing was written to it.</value>
	public required string Stderr { get; init; }

	/// <summary>Gets the target command's own exit status.</summary>
	/// <value>The exit code the command returned inside the node, or <see langword="null"/> when the underlying exec mechanism did not report one.</value>
	public required long? ExitCode { get; init; }
}
