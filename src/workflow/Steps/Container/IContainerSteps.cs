// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Container;

/// <summary>Steps that run containers of the images the host allows.</summary>
public interface IContainerSteps
{
	/// <summary>Runs one container to its end and returns its exit code and logs.</summary>
	/// <param name="request">The image, command, environment and key.</param>
	/// <param name="context">The running step, which the engine supplies.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that stops and removes the container.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the exit code, which is not zero for a command that failed, and the logs.</returns>
	/// <exception cref="StepFailureException">The request is refused, the key belongs to another run, the time ran out or the engine failed.</exception>
	/// <remarks>The container is removed when the step ends. A repeat after that runs the image again.</remarks>
	[Step(Name = "Container/Run", Version = "V1", Label = "Run a container",
		Description = "Runs an allowed image with fixed limits.", ConnectionsMarked = true)]
	Task<ContainerRunResultV1> RunV1Async(ContainerRunRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
