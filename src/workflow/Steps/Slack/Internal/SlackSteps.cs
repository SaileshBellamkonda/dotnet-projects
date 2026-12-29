// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Steps.Slack.Internal;

/// <summary>Runs the steps of <see cref="ISlackSteps"/>.</summary>
/// <param name="source">Where the connections are looked up.</param>
/// <param name="clients">Gives the client of a connection.</param>
/// <param name="redactor">Takes the secrets of a connection out of what Slack sent.</param>
/// <param name="clock">Reads the time that a delay given as a date is counted from.</param>
/// <param name="logger">Where a failed request is logged, if anywhere.</param>
/// <param name="meterFactory">Makes the meter of the counters, or <see langword="null"/> for the shared one.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed partial class SlackSteps(
	IConnectionSource source,
	IConnectionHttpClientProvider clients,
	IConnectionRedactor redactor,
	TimeProvider clock,
	ILogger<SlackSteps>? logger = null,
	IMeterFactory? meterFactory = null) : ISlackSteps
{
	private const string POST_STEP = "Slack/PostMessage";

	private const string UPDATE_STEP = "Slack/UpdateMessage";

	private const string FIND_USER_STEP = "Slack/FindUser";

	private readonly SlackApi _api = new(source, clients, redactor, clock, logger);

	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	/// <inheritdoc />
	public Task<SlackPostMessageResultV1> PostMessageV1Async(
		SlackPostMessageRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync(POST_STEP, "step.slack_post_message", () => PostAsync(request, context?.StepName, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<SlackUpdateMessageResultV1> UpdateMessageV1Async(
		SlackUpdateMessageRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync(UPDATE_STEP, "step.slack_update_message", () => UpdateAsync(request, context?.StepName, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<SlackFindUserResultV1> FindUserV1Async(
		SlackFindUserRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync(FIND_USER_STEP, "step.slack_find_user", () => FindAsync(request, context?.StepName, cancellationToken), cancellationToken);
	}

	private async Task<SlackPostMessageResultV1> PostAsync(SlackPostMessageRequestV1 request, string? stepName, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Channel);
		ArgumentNullException.ThrowIfNull(request.Text);

		SlackMessageBody body = SlackMessageBody.Post(request.Channel, SlackText.Escape(request.Text), request.Blocks, request.ThreadTimestamp);
		(SlackMessageReply reply, IConnectionRedaction redaction) = await _api.CallAsync(
			stepName, POST_STEP, request.Connection, "chat.postMessage", body, SlackJsonContext.Default.SlackMessageReply, cancellationToken)
			.ConfigureAwait(false);

		return new SlackPostMessageResultV1(
			SlackApi.Required(reply.Channel, POST_STEP, request.Connection, redaction),
			SlackApi.Required(reply.Ts, POST_STEP, request.Connection, redaction));
	}

	private async Task<SlackUpdateMessageResultV1> UpdateAsync(SlackUpdateMessageRequestV1 request, string? stepName, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Channel);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Timestamp);
		ArgumentNullException.ThrowIfNull(request.Text);

		SlackMessageBody body = SlackMessageBody.Update(request.Channel, request.Timestamp, SlackText.Escape(request.Text), request.Blocks);
		(SlackMessageReply reply, IConnectionRedaction redaction) = await _api.CallAsync(
			stepName, UPDATE_STEP, request.Connection, "chat.update", body, SlackJsonContext.Default.SlackMessageReply, cancellationToken)
			.ConfigureAwait(false);

		return new SlackUpdateMessageResultV1(
			SlackApi.Required(reply.Channel, UPDATE_STEP, request.Connection, redaction),
			SlackApi.Required(reply.Ts, UPDATE_STEP, request.Connection, redaction));
	}

	private async Task<SlackFindUserResultV1> FindAsync(SlackFindUserRequestV1 request, string? stepName, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Email);

		(SlackUserReply reply, IConnectionRedaction redaction) = await _api.CallAsync(
			stepName, FIND_USER_STEP, request.Connection, "users.lookupByEmail?email=" + Uri.EscapeDataString(request.Email), body: null,
			SlackJsonContext.Default.SlackUserReply, cancellationToken).ConfigureAwait(false);

		SlackUser user = reply.User ?? throw SlackApi.NoResult(FIND_USER_STEP, request.Connection);
		return new SlackFindUserResultV1(
			SlackApi.Required(user.Id, FIND_USER_STEP, request.Connection, redaction),
			SlackApi.Optional(user.TeamId, redaction),
			SlackApi.Optional(user.Name, redaction),
			user.IsBot,
			user.Deleted);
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
