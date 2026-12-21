// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.Workflow.Steps;

/// <summary>
/// The step contract of a package that exists only in the tests: one step whose body a test writes, to put the facade of <c>NetTiller.Workflow.Steps</c> through the cases that the steps of the pack do not reach.
/// </summary>
/// <remarks>
/// The package registers its step through <c>AddContributedSteps</c> with the pack <c>Probe</c>, and writes the body against the public surface of the facade alone, as any package outside NetTiller does.
/// </remarks>
internal interface IProbeSteps
{
	/// <summary>
	/// Runs the body that the test gave the step.
	/// </summary>
	/// <param name="cancellationToken">The token of the engine.</param>
	/// <returns>What the body returned.</returns>
	[Step(Name = "Probe/Run", Version = "V1")]
	Task<string> RunAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// The implementation of <see cref="IProbeSteps"/>: it runs the body that the test gave it with the context that the facade created it with.
/// </summary>
/// <param name="context">The context of the resolution.</param>
/// <param name="behavior">The body.</param>
internal sealed class ProbeSteps(DeviceStepContext context, Func<DeviceStepContext, CancellationToken, Task<string>> behavior) : IProbeSteps
{
	/// <summary>The name of the step as the contract declares it.</summary>
	internal const string NAME = "Probe/Run";

	/// <inheritdoc/>
	public Task<string> RunAsync(CancellationToken cancellationToken = default) => behavior(context, cancellationToken);
}
