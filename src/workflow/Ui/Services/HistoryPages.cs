// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Services;

/// <summary>
/// Reads the history of one execution as a summary, a page at a time where the API pages it, so that no single response
/// carries all of a long history.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class HistoryPages
{
	/// <summary>The most events one read asks for.</summary>
	public const int PAGE_SIZE = 500;

	private const string NEXT_SEQUENCE_HEADER = "X-Next-Sequence";

	/// <summary>Reads where the page after a full one starts.</summary>
	/// <param name="response">The response that carried a page.</param>
	/// <returns>The sequence number to read after, or <see langword="null"/> when the page was the last one.</returns>
	public static long? NextSequence(IApiResponse response)
	{
		ArgumentNullException.ThrowIfNull(response);

		return response.Headers?.TryGetValues(NEXT_SEQUENCE_HEADER, out IEnumerable<string>? values) == true
			&& long.TryParse(values.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out long next)
				? next
				: null;
	}

	/// <summary>Reads the summary of an execution's history, from its start or from after a sequence number the caller holds.</summary>
	/// <param name="client">The client of the workflow API.</param>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance.</param>
	/// <param name="executionId">The execution.</param>
	/// <param name="paged">Whether the API reads a history a page at a time; without it the whole history is asked for at once.</param>
	/// <param name="afterSequence">
	/// The sequence number of the last event the caller holds, so that only what follows is read, or <see langword="null"/>
	/// for the whole history. A server that does not page ignores it and answers with everything, so it is used only where
	/// <paramref name="paged"/> is <see langword="true"/>.
	/// </param>
	/// <param name="action">What is being attempted, completing the sentence "Could not ...".</param>
	/// <param name="cancellationToken">A token to stop reading.</param>
	/// <returns>A task completing with the events, oldest first, or with why they could not all be read.</returns>
	/// <remarks>The reads are canceled through <paramref name="cancellationToken"/>.</remarks>
	public static async Task<(IReadOnlyList<WorkflowHistoryEventResponse>? Events, string? Error)> ReadSummaryAsync(
		IWorkflowApiClient client,
		string taskHub,
		string instanceId,
		string executionId,
		bool paged,
		long? afterSequence,
		string action,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentException.ThrowIfNullOrWhiteSpace(taskHub);
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(executionId);
		ArgumentException.ThrowIfNullOrWhiteSpace(action);

		List<WorkflowHistoryEventResponse> events = [];
		afterSequence = paged ? afterSequence : null;

		while (true)
		{
			ApiResponse<IReadOnlyList<WorkflowHistoryEventResponse>>? response = await WorkflowApiCall
				.TrySendAsync(
					() => client.GetWorkflowHistoryPageAsync(
						taskHub, instanceId, executionId, afterSequence, paged ? PAGE_SIZE : null, summary: true, cancellationToken: cancellationToken),
					cancellationToken)
				.ConfigureAwait(false);

			if (response is not { IsSuccessStatusCode: true, Content: { } page })
			{
				return (null, WorkflowApiCall.DescribeFailure(action, response));
			}

			events.AddRange(page);

			// A page that is not full carries no header: it is the last one.
			if (!paged || NextSequence(response) is not { } next)
			{
				return (events, null);
			}

			// A cursor that does not move on would be read for ever.
			if (next <= afterSequence)
			{
				return (null, $"Could not {action}: the API did not move on to the next page.");
			}

			afterSequence = next;
		}
	}
}
