// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// The part of <see cref="DescriptorFlows"/> that runs the setup steps of a platform on their own.
/// </summary>
/// <remarks>
/// <para>
/// A platform whose login does not always land at its prompt (a Junos login can land in a shell that
/// has to be left first) or whose steps are followed by a probe of its own (PAN-OS asks for its system information) prepares the session itself, with the steps of the descriptor run by
/// <see cref="RunSetupAsync"/> where the platform wants them.
/// </para>
/// </remarks>
internal static partial class DescriptorFlows
{
	/// <summary>Runs the setup steps of the platform, in order.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>A task that completes when the last step is done.</returns>
	/// <remarks>The steps are run exactly as <see cref="PrepareAsync"/> runs them: the echo, the reply, the settle, and the search for the prompt after a step that asks for it.</remarks>
	internal static ValueTask RunSetupAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		return RunStepsAsync(context, context.Descriptor.Setup, cancellationToken);
	}

	/// <summary>Runs setup steps that a platform keeps beside the list of its descriptor, in order.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="steps">The steps.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>A task that completes when the last step is done.</returns>
	/// <remarks>
	/// The steps are run exactly as the steps of <see cref="PlatformDescriptor.Setup"/> are. A platform whose preparation needs a step where the list cannot put it (before the session reaches the privileged mode, or
	/// inside the configuration mode) keeps the step as data of its own and runs it here; the steps of the list are also the ones a detection runs, so a step that belongs to one place only stays out of it.
	/// </remarks>
	internal static async ValueTask RunStepsAsync(DriverContext context, IReadOnlyList<SetupStep> steps, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(steps);

		foreach (SetupStep step in steps)
		{
			await RunStepAsync(context, step, cancellationToken).ConfigureAwait(false);
		}
	}
}
