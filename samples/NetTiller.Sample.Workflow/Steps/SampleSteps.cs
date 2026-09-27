// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample.Workflow.Steps;

/// <summary>
/// The implementation of <see cref="ISampleSteps"/>.
/// </summary>
/// <remarks>
/// <para>
/// The step is written against the facade of <c>NetTiller.Workflow.Steps</c> alone: the target comes from the runner (which applies the host's policy on a connection override), a problem that the step finds itself becomes a failure that the runner
/// creates, and the work that reaches the device runs inside <see cref="DeviceStepRunner.RunAsync"/>, which gives it the deadline, the failure mapping and the scrubbing of NetTiller. The step reads from the device and never changes it.
/// </para>
/// </remarks>
/// <param name="context">What the facade created the steps with: the client of the credential domain and the runner that runs a body under the deadline, the failure mapping and the scrubbing of NetTiller.</param>
internal sealed class SampleSteps(DeviceStepContext context) : ISampleSteps
{
	private const int MAX_TEXT_LENGTH = 256;

	private const string INVALID_TEXT = "The text must be one line of printable characters, at most 256 of them.";

	private static readonly DeviceStepRunOptions _reads = new() { ChangesDevice = false };

	/// <inheritdoc/>
	public async Task<EchoStepResultV1> EchoAsync(EchoStepRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceStepRunner runner = context.Runner;
		DeviceTarget target = runner.ResolveTarget(request.Connection);
		string text = request.Text;
		if (string.IsNullOrWhiteSpace(text) || text.Length > MAX_TEXT_LENGTH || text.Any(char.IsControl))
		{
			throw runner.CreateFailure(SampleStepConstants.STEP_ECHO_NAME, target, DeviceErrorCodes.UNSUPPORTED, INVALID_TEXT, deviceMayHaveChanged: false);
		}

		return await runner.RunAsync(
			SampleStepConstants.STEP_ECHO_NAME,
			target,
			async token =>
			{
				CommandResult answer = await context.Client.SendCommandAsync(target, $"echo {text}", cancellationToken: token).ConfigureAwait(false);
				(string? output, bool truncated) = runner.BoundOutput(answer.Output);
				return new EchoStepResultV1 { Text = output ?? string.Empty, Truncated = truncated };
			},
			_reads,
			cancellationToken).ConfigureAwait(false);
	}
}
