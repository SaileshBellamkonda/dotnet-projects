// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// Defines SSH command execution and connectivity step methods for workflows.
/// </summary>
/// <remarks>
/// <para>
/// Provides remote command execution, multi-command execution, and connectivity probing over SSH. The connection
/// target's account and every credential used to authenticate come exclusively from the worker's configured
/// options; a request may only override the host and port (see <see cref="SshConnectionOverrideV1"/>).
/// </para>
/// <para>
/// When registered with a service key, the runtime step name is prefixed with that key (for example,
/// <c>"Jumpbox/Ssh/ExecuteCommand"</c>), and the keyed registration determines which set of configured credentials
/// a workflow reaches. Schedule this interface's proxies with the matching key rather than adding a
/// credential-selection field to any request — see <see cref="WorkflowRunContextExtensions.CreateClient{T}(Engine.WorkflowRunContext, string?)"/> and
/// <see cref="WorkflowRunContextExtensions.CreateRetryableClient{T}"/>.
/// </para>
/// <para>
/// Execution over SSH is not idempotent: a retry of a failed step re-runs the command. Workflows that schedule
/// these steps with retry policies should ensure the underlying commands are safe to repeat, or should schedule
/// with no retries.
/// </para>
/// </remarks>
/// <seealso cref="ISftpSteps"/>
/// <seealso cref="SshCommandRequestV1"/>
/// <seealso href="https://github.com/sshnet/SSH.NET">SSH.NET</seealso>
public interface ISshSteps
{
	/// <summary>
	/// Executes a single command over SSH and returns its exit status and captured output.
	/// </summary>
	/// <param name="request">The command to execute and the options controlling its execution.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns an
	/// <see cref="SshCommandResultV1"/> describing the outcome.
	/// </returns>
	/// <remarks>
	/// Canceling <paramref name="cancellationToken"/> (a worker abort, a lost lease or an attempt timeout) ends the connect or
	/// the wait for the command with an <see cref="OperationCanceledException"/>; the same holds for every step of this
	/// interface and of <see cref="ISftpSteps"/>. SSH.NET asks the server to end a running command with a signal, which a
	/// server may not honor. <see cref="SshOptions.ConnectionTimeout"/> and <see cref="SshOptions.CommandTimeout"/> still
	/// bound a hung connect or command.
	/// </remarks>
	[Step(Name = "Ssh/ExecuteCommand", Version = "V1")]
	Task<SshCommandResultV1> ExecuteCommandV1Async(SshCommandRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Executes a sequence of independent commands over a single SSH connection.
	/// </summary>
	/// <param name="request">The commands to execute and the options controlling their execution.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns an
	/// <see cref="SshScriptResultV1"/> containing the per-command results.
	/// </returns>
	[Step(Name = "Ssh/ExecuteScript", Version = "V1")]
	Task<SshScriptResultV1> ExecuteScriptV1Async(SshScriptRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Probes SSH connectivity to a host without executing a command.
	/// </summary>
	/// <param name="request">The connectivity probe request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns an
	/// <see cref="SshConnectivityResultV1"/> describing whether the probe succeeded.
	/// </returns>
	[Step(Name = "Ssh/TestConnection", Version = "V1")]
	Task<SshConnectivityResultV1> TestConnectionV1Async(SshConnectivityRequestV1 request, CancellationToken cancellationToken = default);
}
