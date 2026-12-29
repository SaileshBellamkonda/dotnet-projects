// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Steps.Teams.Internal;

/// <summary>Runs the steps of <see cref="ITeamsSteps"/>.</summary>
/// <param name="source">Where the connections are looked up.</param>
/// <param name="clients">Gives the client of a connection.</param>
/// <param name="redactor">Takes the secrets of a connection out of what the service sent.</param>
/// <param name="clock">Reads the time that a delay given as a date is counted from.</param>
/// <param name="logger">Where a failed request is logged, if anywhere.</param>
/// <param name="meterFactory">Makes the meter of the counters, or <see langword="null"/> for the shared one.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class TeamsSteps(
	IConnectionSource source,
	IConnectionHttpClientProvider clients,
	IConnectionRedactor redactor,
	TimeProvider clock,
	ILogger<TeamsSteps>? logger = null,
	IMeterFactory? meterFactory = null) : ITeamsSteps
{
	private const string POST_STEP = "Teams/PostMessage";

	private const string UPDATE_STEP = "Teams/UpdateMessage";

	private const string WEBHOOK_STEP = "Teams/PostWebhookCard";

	private readonly TeamsApi _api = new(source, clients, redactor, clock, logger);

	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	/// <inheritdoc />
	public Task<TeamsPostMessageResultV1> PostMessageV1Async(
		TeamsPostMessageRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync(POST_STEP, "step.teams_post_message", () => PostAsync(request, context?.StepName, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<TeamsUpdateMessageResultV1> UpdateMessageV1Async(
		TeamsUpdateMessageRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync(UPDATE_STEP, "step.teams_update_message", () => UpdateAsync(request, context?.StepName, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<TeamsPostWebhookCardResultV1> PostWebhookCardV1Async(
		TeamsPostWebhookCardRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync(WEBHOOK_STEP, "step.teams_post_webhook_card", () => PostCardAsync(request, context?.StepName, cancellationToken), cancellationToken);
	}

	// An id is escaped whole, so that it stays one segment; the address builder refuses one that is a dot segment.
	private static string Activities(string conversationId)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(conversationId);
		return $"v3/conversations/{Uri.EscapeDataString(conversationId)}/activities";
	}

	private static string Activity(string conversationId, string activityId)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(activityId);
		return $"{Activities(conversationId)}/{Uri.EscapeDataString(activityId)}";
	}

	private async Task<TeamsPostMessageResultV1> PostAsync(TeamsPostMessageRequestV1 request, string? stepName, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request.Text);
		string path = request.ReplyToActivityId is { } answered ? Activity(request.ConversationId, answered) : Activities(request.ConversationId);

		(_, byte[] answer, IConnectionRedaction redaction) = await _api.SendAsync(
			stepName, POST_STEP, request.Connection, HttpMethod.Post, path, TeamsActivity.OfBot(request.Text, request.Card), cancellationToken)
			.ConfigureAwait(false);

		return new TeamsPostMessageResultV1(request.ConversationId, TeamsApi.MessageId(answer, POST_STEP, request.Connection, redaction));
	}

	private async Task<TeamsUpdateMessageResultV1> UpdateAsync(TeamsUpdateMessageRequestV1 request, string? stepName, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request.Text);
		string path = Activity(request.ConversationId, request.ActivityId);

		// The service need not name the message again, so an accepted update is its result
		_ = await _api.SendAsync(
			stepName, UPDATE_STEP, request.Connection, HttpMethod.Put, path, TeamsActivity.OfBot(request.Text, request.Card), cancellationToken)
			.ConfigureAwait(false);

		return new TeamsUpdateMessageResultV1(request.ConversationId, request.ActivityId);
	}

	private async Task<TeamsPostWebhookCardResultV1> PostCardAsync(
		TeamsPostWebhookCardRequestV1 request, string? stepName, CancellationToken cancellationToken)
	{
		if ((request.Card is null) == string.IsNullOrWhiteSpace(request.Text))
		{
			throw new ArgumentException("A webhook takes a card or a text, one of the two.");
		}

		// The webhook is the whole address of the connection, so nothing is added to it
		(int status, _, _) = await _api.SendAsync(
			stepName, WEBHOOK_STEP, request.Connection, HttpMethod.Post, string.Empty,
			TeamsActivity.OfWebhook(request.Card ?? TeamsTextCard.Create(request.Text!)), cancellationToken).ConfigureAwait(false);

		return new TeamsPostWebhookCardResultV1(status);
	}

	private async Task<TResult> RunAsync<TResult>(string step, string counter, Func<Task<TResult>> run, CancellationToken cancellationToken)
	{
		UpDownCounter<long> active = _meter.CreateUpDownCounter<long>(counter + ".active");
		_meter.CreateCounter<long>(counter + ".runs").Add(1);
		active.Add(1);
		try
		{
			return await run().ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			_meter.CreateCounter<long>(counter + ".failures").Add(1);
			if (exception is StepFailureException)
			{
				throw;
			}

			// These are written here or by the connection and quote nothing of the service; of any other only the type goes on.
			throw exception is ConnectionException or ArgumentException or InvalidOperationException
				? new StepFailureException(exception.Message, exception)
				: new StepFailureException($"{step} failed with {exception.GetType().Name}.", (FailureDetails?)null);
		}
		finally
		{
			active.Add(-1);
		}
	}
}
