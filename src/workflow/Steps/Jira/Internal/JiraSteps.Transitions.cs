// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>The transition steps.</summary>
internal sealed partial class JiraSteps
{
	private const string LIST_TRANSITIONS_STEP = "Jira/ListTransitions";

	private const string TRANSITION_STEP = "Jira/Transition";

	/// <inheritdoc />
	public Task<JiraListTransitionsResultV1> ListTransitionsV1Async(
		JiraListTransitionsRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		JiraCall call = new(LIST_TRANSITIONS_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.jira_list_transitions", () => ListAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<JiraTransitionResultV1> TransitionV1Async(
		JiraTransitionRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		JiraCall call = new(TRANSITION_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.jira_transition", () => MoveAsync(request, call, cancellationToken), cancellationToken);
	}

	private static string TransitionsPath(string issueKey) => IssuePath(issueKey) + "/transitions";

	// The transition with this id, or else the only one with this name
	private static JiraTransitionReply Picked(
		IReadOnlyList<JiraTransitionReply> transitions, string named, JiraCall call, IConnectionRedaction redaction)
	{
		if (transitions.FirstOrDefault(transition => string.Equals(transition.Id, named, StringComparison.Ordinal)) is { } byId)
		{
			return byId;
		}

		List<JiraTransitionReply> byName = [.. transitions.Where(transition => string.Equals(transition.Name, named, StringComparison.OrdinalIgnoreCase))];
		if (byName.Count == 1)
		{
			return byName[0];
		}

		// The ids and names are text of Jira: redacted before they are cut
		string what = byName.Count == 0
			? $"found no transition '{JiraText.Cut(named, JiraLimits.MAX_TEXT_LENGTH)}' that the issue can make. It can make: "
				+ Listed(transitions.Select(static transition => $"{transition.Name} ({transition.Id})"))
			: $"found more than one transition '{JiraText.Cut(named, JiraLimits.MAX_TEXT_LENGTH)}'. Give the id: "
				+ Listed(byName.Select(static transition => transition.Id));
		throw new StepFailureException($"{call.Step} through the connection '{call.Connection}' {what}.", (FailureDetails?)null);

		string Listed(IEnumerable<string?> items)
			=> string.Join(", ", items) is { Length: > 0 } list ? JiraText.Cut(redaction.Redact(list), JiraLimits.MAX_TEXT_LENGTH) : "none";
	}

	// The transitions that the account of the connection can make from the status of the issue
	private async Task<JiraReply<IReadOnlyList<JiraTransitionReply>>> AvailableAsync(
		string issueKey, JiraCall call, CancellationToken cancellationToken)
	{
		JiraReply<JiraTransitionList> reply = await Client
			.GetAsync(call, TransitionsPath(issueKey), JiraJsonContext.Default.JiraTransitionList, cancellationToken)
			.ConfigureAwait(false);
		List<JiraTransitionReply> transitions = reply.Body.Transitions ?? throw JiraClient.NoResult(call);
		if (transitions.Any(static transition => string.IsNullOrEmpty(transition?.Id)))
		{
			throw JiraClient.NoResult(call);
		}

		return new JiraReply<IReadOnlyList<JiraTransitionReply>>(
			[.. transitions.Where(static transition => transition.IsAvailable != false)], reply.Redaction, reply.BaseAddress);
	}

	private async Task<JiraListTransitionsResultV1> ListAsync(
		JiraListTransitionsRequestV1 request, JiraCall call, CancellationToken cancellationToken)
	{
		JiraReply<IReadOnlyList<JiraTransitionReply>> reply = await AvailableAsync(request.IssueKey, call, cancellationToken).ConfigureAwait(false);

		return new JiraListTransitionsResultV1(
		[
			.. reply.Body.Take(JiraLimits.MAX_ITEMS).Select(transition => new JiraAvailableTransitionV1(
				Required(reply.Text(transition.Id), call), reply.Text(transition.Name) ?? string.Empty, reply.Text(transition.To?.Name))),
		]);
	}

	private async Task<JiraTransitionResultV1> MoveAsync(
		JiraTransitionRequestV1 request, JiraCall call, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Transition);
		JiraReply<IReadOnlyList<JiraTransitionReply>> available =
			await AvailableAsync(request.IssueKey, call, cancellationToken).ConfigureAwait(false);
		JiraTransitionReply transition = Picked(available.Body, request.Transition, call, available.Redaction);

		// Jira answers without a body
		_ = await Client.SendAsync(
			call, HttpMethod.Post, TransitionsPath(request.IssueKey), new JiraTransitionWrite(new JiraTransitionRef(transition.Id!)),
			JiraJsonContext.Default.JiraTransitionWrite, JiraJsonContext.Default.JiraTransitionList, cancellationToken).ConfigureAwait(false);

		return new JiraTransitionResultV1(request.IssueKey, available.Text(transition.To?.Name));
	}
}
