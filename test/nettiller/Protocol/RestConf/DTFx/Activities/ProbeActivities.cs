// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities;

/// <summary>
/// The activity contract of a package that exists only in the tests: one activity whose body a test writes, to put the facade of <c>NetTiller.DTFx.Activities</c> through the cases that the activities of the pack do not reach.
/// </summary>
/// <remarks>
/// The package registers its activity through <c>AddContributedActivities</c> with the pack <c>Probe</c>, and writes the body against the public surface of the facade alone, as any package outside NetTiller does.
/// </remarks>
internal interface IProbeActivities
{
	/// <summary>
	/// Runs the body that the test gave the activity.
	/// </summary>
	/// <param name="input">The input of the activity, which the body ignores.</param>
	/// <returns>What the body returned.</returns>
	[Activity(Name = "Probe/Run", Version = "V1")]
	Task<string> RunAsync(string input);
}

/// <summary>
/// The implementation of <see cref="IProbeActivities"/>: it runs the body that the test gave it with the context that the facade created it with.
/// </summary>
/// <param name="context">The context of the resolution.</param>
/// <param name="behavior">The body.</param>
internal sealed class ProbeActivities(DeviceActivityContext context, Func<DeviceActivityContext, Task<string>> behavior) : IProbeActivities
{
	/// <summary>The name of the activity as the contract declares it.</summary>
	internal const string NAME = "Probe/Run";

	/// <inheritdoc/>
	public Task<string> RunAsync(string input) => behavior(context);
}
