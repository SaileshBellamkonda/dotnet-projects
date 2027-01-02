// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.PowerShell;

/// <summary>Defines the step that runs a configured PowerShell script.</summary>
/// <remarks>
/// <para>
/// A request names a script of <see cref="PowerShellStepOptions.Scripts"/> and passes values for parameters that the options declare. It never passes
/// command text. The parameters travel to <c>pwsh</c> as data on its standard input. A script file is trusted code of the worker.
/// </para>
/// <para>
/// With <see cref="PowerShellInvokeRequestV1.Target"/> the script runs on a remote host: over PowerShell SSH remoting (a connection of type
/// <c>pssh</c>) or, from a Windows worker only, over WinRM (a connection of type <c>winrm</c>). Stopping the local process may leave the remote command
/// running.
/// </para>
/// <para>A run is not safe to repeat by default: a workflow that schedules it uses one attempt unless the script is repeatable.</para>
/// </remarks>
public interface IPowerShellSteps
{
	/// <summary>Runs a configured script and returns what it wrote.</summary>
	/// <param name="request">The script, its parameters and where it runs.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection of a target is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that ends the program and its child processes.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the output, the errors, the exit code and whether text was cut.</returns>
	/// <exception cref="StepFailureException">
	/// The script, a parameter, the target or its host is refused (before any process starts), the program cannot be started, the session cannot be
	/// opened, the run passes its timeout, or the script fails while <see cref="PowerShellInvokeRequestV1.FailOnError"/> is set. No message holds a
	/// secret.
	/// </exception>
	[Step(Name = "PowerShell/Invoke", Version = "V1", Label = "Run a PowerShell script",
		Description = "Runs a configured PowerShell script on the worker or on a remote host.", ConnectionsMarked = true)]
	Task<PowerShellInvokeResultV1> InvokeV1Async(
		PowerShellInvokeRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
