// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Live;

/// <summary>
/// The result of running one command inside a lab node: the exit code, and what the command wrote.
/// </summary>
/// <param name="ExitCode">The command's own exit code; <see langword="null"/> when the exec mechanism reported none.</param>
/// <param name="Stdout">What the command wrote to standard output.</param>
/// <param name="Stderr">What the command wrote to standard error.</param>
internal readonly record struct KernelExecResult(long? ExitCode, string Stdout, string Stderr)
{
	/// <summary>Gets whether the command exited with code zero.</summary>
	public bool Succeeded => ExitCode == 0;

	/// <summary>Gets everything the command wrote, standard output then standard error.</summary>
	public string Text => Stdout + Stderr;
}

/// <summary>
/// Runs a command inside a node of a lab and returns its result: <c>DeployedContainerLab.ExecAsync</c> in production, a fake kernel in the hermetic tests. It is the only door the kernel-backed
/// interface state uses, so everything above it is testable without Docker.
/// </summary>
/// <param name="node">The node name.</param>
/// <param name="command">The command line; wrap it in <c>sh -c "..."</c> where a shell is needed.</param>
/// <param name="cancellationToken">A token that abandons the call.</param>
/// <returns>The result of the command.</returns>
internal delegate Task<KernelExecResult> KernelExec(string node, string command, CancellationToken cancellationToken);
