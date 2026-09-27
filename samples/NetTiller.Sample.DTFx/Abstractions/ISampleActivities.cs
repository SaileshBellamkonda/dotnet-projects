// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample.DTFx;

/// <summary>
/// Defines the Durable Task activity of the sample pack: one activity that sends a line of text to the device and returns what it printed.
/// </summary>
/// <remarks>
/// <para>
/// The activity is contributed by a package outside NetTiller, through the facade of <c>NetTiller.DTFx.Activities</c>: a failure is raised as a <see cref="DurableTaskFailureException"/> whose reason starts with <c>[NT:&lt;Code&gt;]</c> (see
/// <see cref="DeviceErrorCodes"/> and <see cref="NetTillerFailure"/>). An activity contract takes no cancellation token: the Durable Task worker passes none, so the deadline of the activity, the activity timeout of the credential domain, is the only bound on how
/// long it runs.
/// </para>
/// <para>
/// When the activity is registered with a service key, the runtime activity name is prefixed with that key, and the keyed registration decides which configured credentials an orchestration reaches.
/// </para>
/// </remarks>
public interface ISampleActivities
{
	/// <summary>
	/// Sends a line of text to the device and returns what the device printed for it.
	/// </summary>
	/// <param name="request">The text to send and the optional override of the connection target.</param>
	/// <returns>A task that returns the scrubbed and bounded output of the device.</returns>
	[Activity(Name = SampleActivityConstants.ACT_ECHO_NAME, Version = SampleActivityConstants.ACT_ECHO_VERSION)]
	Task<EchoActivityResultV1> EchoAsync(EchoActivityRequestV1 request);
}
