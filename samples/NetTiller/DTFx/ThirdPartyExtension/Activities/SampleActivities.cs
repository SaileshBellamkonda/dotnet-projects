// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample.DTFx.Activities;

/// <summary>
/// The implementation of <see cref="ISampleActivities"/>.
/// </summary>
/// <remarks>
/// <para>
/// The activity is written against the facade of <c>NetTiller.DTFx.Activities</c> alone: the target comes from the runner (which applies the host's policy on a connection override), a problem that the activity finds itself becomes a failure that the
/// runner creates, and the work that reaches the device runs inside <see cref="DeviceActivityRunner.RunAsync"/>, which gives it the deadline, the failure mapping and the scrubbing of NetTiller. The Durable Task worker passes an activity no cancellation
/// token and does not cancel a running activity when it stops, so the body receives the token of the deadline, and an activity that outlives the lock of its work item is run again: this one reads from the device and never changes it, so it is safe to repeat.
/// </para>
/// </remarks>
/// <param name="context">What the facade created the activities with: the client of the credential domain and the runner that runs a body under the deadline, the failure mapping and the scrubbing of NetTiller.</param>
internal sealed class SampleActivities(DeviceActivityContext context) : ISampleActivities
{
	private const int MAX_TEXT_LENGTH = 256;

	private const string INVALID_TEXT = "The text must be one line of printable characters, at most 256 of them.";

	private static readonly DeviceActivityRunOptions _reads = new() { ChangesDevice = false };

	/// <inheritdoc/>
	public async Task<EchoActivityResultV1> EchoAsync(EchoActivityRequestV1 request)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceActivityRunner runner = context.Runner;
		DeviceTarget target = runner.ResolveTarget(request.Connection);
		string text = request.Text;
		if (string.IsNullOrWhiteSpace(text) || text.Length > MAX_TEXT_LENGTH || text.Any(char.IsControl))
		{
			throw runner.CreateFailure(SampleActivityConstants.ACT_ECHO_NAME, target, DeviceErrorCodes.UNSUPPORTED, INVALID_TEXT, deviceMayHaveChanged: false);
		}

		return await runner.RunAsync(
			SampleActivityConstants.ACT_ECHO_NAME,
			target,
			async token =>
			{
				CommandResult answer = await context.Client.SendCommandAsync(target, $"echo {text}", cancellationToken: token).ConfigureAwait(false);
				(string? output, bool truncated) = runner.BoundOutput(answer.Output);
				return new EchoActivityResultV1 { Text = output ?? string.Empty, Truncated = truncated };
			},
			_reads).ConfigureAwait(false);
	}
}
