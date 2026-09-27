// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample.Workflow;

/// <summary>
/// Defines the workflow step of the sample pack: one step that sends a line of text to the device and returns what it printed.
/// </summary>
/// <remarks>
/// <para>
/// The step is contributed by a package outside NetTiller, through the facade of <c>NetTiller.Workflow.Steps</c>: a failure is raised as a <see cref="StepFailureException"/> whose message starts with <c>[NT:&lt;Code&gt;]</c> (see
/// <see cref="DeviceErrorCodes"/> and <see cref="NetTillerFailure"/>), and the <see cref="CancellationToken"/> observes a lost lease or a worker shutdown, not a deadline: the deadline of the step is the step timeout of the credential domain.
/// </para>
/// <para>
/// When the step is registered with a service key, the runtime step name is prefixed with that key, and the keyed registration decides which configured credentials a workflow reaches.
/// </para>
/// </remarks>
public interface ISampleSteps
{
	/// <summary>
	/// Sends a line of text to the device and returns what the device printed for it.
	/// </summary>
	/// <param name="request">The text to send and the optional override of the connection target.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the scrubbed and bounded output of the device.</returns>
	[Step(Name = SampleStepConstants.STEP_ECHO_NAME, Version = SampleStepConstants.STEP_ECHO_VERSION)]
	Task<EchoStepResultV1> EchoAsync(EchoStepRequestV1 request, CancellationToken cancellationToken = default);
}
