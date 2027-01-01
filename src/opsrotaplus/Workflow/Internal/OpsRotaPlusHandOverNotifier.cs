// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.OpsRotaPlus.Workflow.HandOver;
using GoldBull.Workflow;

namespace GoldBull.OpsRotaPlus.Workflow.Internal;

/// <summary>Starts the hand-over workflow for a notice.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by dependency injection.")]
internal sealed class OpsRotaPlusHandOverNotifier(IWorkflowClient client) : IOpsRotaPlusHandOverNotifier
{
	/// <inheritdoc/>
	public async Task NotifyAsync(HandOverNotice notice, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(notice);

		if (notice.RecipientIds.Count == 0)
		{
			return;
		}

		try
		{
			await client
				.StartWorkflowAsync(
					HandOverNames.InstanceId(notice.OverrideId, notice.Cancelled),
					HandOverNames.HAND_OVER_WORKFLOW,
					HandOverNames.VERSION,
					new HandOverInputV1(notice.OverrideId, [.. notice.RecipientIds], notice.Cancelled),
					cancellationToken)
				.ConfigureAwait(false);
		}
		catch (WorkflowInstanceAlreadyExistsException)
		{
			// The notice of this override is already under way.
		}
	}
}
