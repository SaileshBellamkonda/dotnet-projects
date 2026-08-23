// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh;

/// <summary>
/// Defines SSH command execution and connectivity activity methods for DTFx orchestrations.
/// </summary>
/// <remarks>
/// <para>
/// Provides remote command execution, multi-command execution, and connectivity probing over SSH. The connection
/// target's account and every credential used to authenticate come exclusively from the worker's configured
/// options; a request may only override the host and port (see <see cref="SshConnectionOverrideV1"/>).
/// </para>
/// <para>
/// When registered with a service key, the runtime activity name is prefixed with that key (for example,
/// <c>"Jumpbox/Ssh/ExecuteCommand"</c>), and the keyed registration determines which set of configured credentials
/// an orchestration reaches. Schedule this interface's proxies with the matching key rather than adding a
/// credential-selection field to any request.
/// </para>
/// <para>
/// Execution over SSH is not idempotent: a DTFx retry of a failed activity re-runs the command. Orchestrations that
/// schedule these activities with retry policies should ensure the underlying commands are safe to repeat, or should
/// schedule with no retries.
/// </para>
/// </remarks>
/// <seealso cref="ISftpActivities"/>
/// <seealso cref="SshCommandRequestV1"/>
/// <seealso href="https://github.com/sshnet/SSH.NET">SSH.NET</seealso>
public interface ISshActivities
{
	/// <summary>
	/// Executes a single command over SSH and returns its exit status and captured output.
	/// </summary>
	/// <param name="request">The command to execute and the options controlling its execution.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns an
	/// <see cref="SshCommandResultV1"/> describing the outcome.
	/// </returns>
	[Activity(Name = "Ssh/ExecuteCommand", Version = "V1")]
	Task<SshCommandResultV1> ExecuteCommandV1Async(SshCommandRequestV1 request);

	/// <summary>
	/// Executes a sequence of independent commands over a single SSH connection.
	/// </summary>
	/// <param name="request">The commands to execute and the options controlling their execution.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns an
	/// <see cref="SshScriptResultV1"/> containing the per-command results.
	/// </returns>
	[Activity(Name = "Ssh/ExecuteScript", Version = "V1")]
	Task<SshScriptResultV1> ExecuteScriptV1Async(SshScriptRequestV1 request);

	/// <summary>
	/// Probes SSH connectivity to a host without executing a command.
	/// </summary>
	/// <param name="request">The connectivity probe request.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns an
	/// <see cref="SshConnectivityResultV1"/> describing whether the probe succeeded.
	/// </returns>
	[Activity(Name = "Ssh/TestConnection", Version = "V1")]
	Task<SshConnectivityResultV1> TestConnectionV1Async(SshConnectivityRequestV1 request);
}
