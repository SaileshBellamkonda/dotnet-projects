// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Services;

namespace GoldBull.Workflow.Ui.Components;

public partial class InstanceListView
{
	// The instances the action does not apply to are named by number only and left out of the request.
	private async Task ConfirmBulkAsync(BulkOperation operation, IReadOnlyCollection<WorkflowInstanceResponse> selected)
	{
		// A button that is disabled can still be pressed before the page shows it so.
		if (_sending || _confirming)
		{
			return;
		}

		ClearOutcome();

		string[] instanceIds = [.. selected.Where(instance => operation.AppliesTo(instance.Status)).Select(static instance => instance.InstanceId)];
		int others = selected.Count - instanceIds.Length;

		if (instanceIds.Length == 0)
		{
			_actionError = $"None of the selected instances is {operation.Applicable}.";
			return;
		}

		if (instanceIds.Length > MAXIMUM_BULK)
		{
			_actionError = string.Create(CultureInfo.InvariantCulture, $"One action takes at most {MAXIMUM_BULK} instances; {instanceIds.Length} are selected.");
			return;
		}

		string message = string.Create(CultureInfo.InvariantCulture, $"{operation.Effect} Instances: {instanceIds.Length}.");
		if (others > 0)
		{
			message += string.Create(CultureInfo.InvariantCulture, $" {others} selected instance(s) are not {operation.Applicable} and are left alone.");
		}

		_confirming = true;
		(bool confirmed, string typed) = await ConfirmDialog.AskAsync(
			Overlays,
			$"{operation.Verb} workflows",
			message,
			operation.Verb,
			operation.Tone,
			showReasonField: true).ConfigureAwait(true);
		_confirming = false;

		if (_disposed || !confirmed)
		{
			return;
		}

		string reason = typed.Length > 0 ? typed : $"{operation.Verb} requested from the UI.";
		await SendBulkAsync(operation, new BulkControlRequest { InstanceIds = instanceIds, Reason = reason }).ConfigureAwait(true);
	}

	private async Task SendBulkAsync(BulkOperation operation, BulkControlRequest request)
	{
		_sending = true;

		ApiResponse<BulkControlResponse>? response = await WorkflowApiCall
			.TrySendAsync(() => operation.SendAsync(WorkflowApiClient, _taskHub, request, _lifetimeToken), _lifetimeToken)
			.ConfigureAwait(true);

		if (_disposed)
		{
			return;
		}

		_sending = false;

		if (response is not { IsSuccessStatusCode: true, Content: { } outcome })
		{
			_actionError = WorkflowApiCall.DescribeRefusal(operation.Action, response);
			return;
		}

		// Accepted means queued: a worker applies it later.
		int accepted = outcome.Results.Count(static result => result.Outcome == ACCEPTED);
		_actionMessage = accepted == 0 ? null : string.Create(CultureInfo.InvariantCulture, $"{operation.Past} requested for {accepted} instance(s).");
		_actionWarning = DescribeUnchanged(outcome.Results);
		await ReloadAsync().ConfigureAwait(true);
	}

	private static string? DescribeUnchanged(IReadOnlyList<BulkControlResult> results)
	{
		string[] groups =
		[
			.. results
				.Where(static result => result.Outcome != ACCEPTED)
				.GroupBy(static result => result.Outcome, StringComparer.Ordinal)
				.Select(static group =>
				{
					string[] ids = [.. group.Select(static result => result.InstanceId)];
					string listed = string.Join(", ", ids.Take(REFUSED_LISTED));
					string more = ids.Length > REFUSED_LISTED ? string.Create(CultureInfo.InvariantCulture, $" and {ids.Length - REFUSED_LISTED} more") : string.Empty;
					return $"{DescribeOutcome(group.Key)}: {listed}{more}";
				}),
		];

		return groups.Length == 0 ? null : $"Not changed. {string.Join(". ", groups)}.";
	}

	private static string DescribeOutcome(string outcome) => outcome switch
	{
		"NotFound" => "Not found",
		"Finished" => "Already finished",
		"Rejected" => "Cannot be controlled",
		"Failed" => "The store did not take the request",
		_ => outcome,
	};

	// Only finished instances can be purged; the API refuses a request that names any other status.
	private async Task ConfirmPurgeAsync(IReadOnlyCollection<WorkflowInstanceResponse> selected)
	{
		if (_sending || _confirming)
		{
			return;
		}

		ClearOutcome();

		string[] instanceIds = [.. selected.Where(static instance => WorkflowStatusText.IsTerminal(instance.Status)).Select(static instance => instance.InstanceId)];
		int unfinished = selected.Count - instanceIds.Length;

		if (instanceIds.Length == 0)
		{
			_actionError = "None of the selected instances has finished, so there is nothing to purge.";
			return;
		}

		string message = string.Create(CultureInfo.InvariantCulture, $"This permanently deletes {instanceIds.Length} instance(s) and their history. This cannot be undone.");
		if (unfinished > 0)
		{
			message += string.Create(CultureInfo.InvariantCulture, $" {unfinished} selected instance(s) have not finished and are left alone.");
		}

		_confirming = true;
		(bool confirmed, _) = await ConfirmDialog.AskAsync(Overlays, "Purge workflows", message, "Purge", UiTone.Error).ConfigureAwait(true);
		_confirming = false;

		if (_disposed || !confirmed)
		{
			return;
		}

		await PurgeAsync(instanceIds).ConfigureAwait(true);
	}

	private async Task PurgeAsync(string[] instanceIds)
	{
		_sending = true;

		// The ids name the instances; the other two parts are required by the API and leave none of them out.
		PurgeWorkflowsRequest request = new()
		{
			CreatedTimeFrom = DateTimeOffset.UnixEpoch,
			RuntimeStatus = WorkflowStatusText.Terminal,
			InstanceIds = instanceIds,
		};

		ApiResponse<PurgeResponse>? response = await WorkflowApiCall
			.TrySendAsync(() => WorkflowApiClient.PurgeWorkflowsAsync(_taskHub, request, _lifetimeToken), _lifetimeToken)
			.ConfigureAwait(true);

		if (_disposed)
		{
			return;
		}

		_sending = false;

		if (response is { IsSuccessStatusCode: true, Content: { } purged })
		{
			_actionMessage = string.Create(CultureInfo.InvariantCulture, $"Purged {purged.DeletedInstanceCount} instance(s).");
			await ReloadAsync().ConfigureAwait(true);
		}
		else
		{
			_actionError = WorkflowApiCall.DescribeRefusal("purge workflows", response);
		}
	}
}
