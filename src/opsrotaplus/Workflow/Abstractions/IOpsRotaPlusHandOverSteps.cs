// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>The steps of the workflow that tells people about an override.</summary>
public interface IOpsRotaPlusHandOverSteps
{
	/// <summary>Tells one person on their own channels: e-mail, SMS and push.</summary>
	/// <param name="request">The override and the person.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> when a send was confirmed, and <see langword="false"/> when there is nothing left to tell.</returns>
	/// <remarks>The step fails when no channel confirmed a send, so that it is tried again.</remarks>
	[Step(Name = "OpsRotaPlus/NotifyHandOver", Version = "V1", Label = "Tell a person about an override",
		Description = "Tells one person that an override was added or cancelled.", ConnectionsMarked = true)]
	Task<bool> NotifyHandOverAsync(NotifyHandOverRequestV1 request, CancellationToken cancellationToken = default);
}
