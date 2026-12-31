// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow;
using GoldBull.Workflow.Attributes;

namespace GoldBull.OpsRotaPlus.Workflow.HandOver;

/// <summary>Tells each person of a notice, retrying until a send is confirmed or the attempts are used up.</summary>
/// <remarks>A run that gives up fails, and the override stays in force and is not marked as notified.</remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The workflow engine creates it.")]
[Workflow(Name = HandOverNames.HAND_OVER_WORKFLOW, Version = HandOverNames.VERSION, Label = "Tell people about an override",
	Description = "Tells the people concerned that an override was added or cancelled.", ConnectionsMarked = true)]
internal sealed class HandOverWorkflow : WorkflowBase<HandOverInputV1, HandOverResultV1>
{
	// About an hour of waits, so that a short outage of a provider loses no notice.
	private static readonly StepRetryPolicy _retry = new(TimeSpan.FromSeconds(30), 12)
	{
		BackoffCoefficient = 2,
		MaxRetryInterval = TimeSpan.FromMinutes(10),
	};

	/// <inheritdoc/>
	protected override async Task<HandOverResultV1> ExecuteAsync(WorkflowRunContext context, HandOverInputV1 input)
	{
		IOpsRotaPlusHandOverSteps steps = context.CreateClient<IOpsRotaPlusHandOverSteps>(new StepCallOptions { Retry = _retry });

		// At once, so that a person who cannot be reached does not hold up the other.
		bool[] told = await Task.WhenAll(input.RecipientIds.Select(userId => steps.NotifyHandOverAsync(new NotifyHandOverRequestV1(input.OverrideId, userId, input.Cancelled))))
			.ConfigureAwait(true);

		return new HandOverResultV1(told.Count(static one => one));
	}
}
