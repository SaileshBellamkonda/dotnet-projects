// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Connections;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Http.HttpResults;

namespace GoldBull.Workflow.Api.Chat;

/// <summary>Receives one Slack interaction: verifies it, acknowledges it, takes the decision and answers.</summary>
/// <remarks>
/// <para>
/// Nothing of a request is read before its signature is verified, which a disabled authorization does not switch off. The
/// signature is the one the webhook receiver checks for the scheme <c>Slack</c>. A refused request answers <c>401</c>, or
/// <c>429</c> once its address has been refused too often; the throttle only changes the answer of a refused request.
/// </para>
/// <para>
/// Slack waits three seconds, so a verified click is acknowledged before anything else is done. The decision and the answer
/// follow on the same request.
/// </para>
/// </remarks>
internal sealed partial class SlackChatCallback
{
	/// <summary>The longest body read. A click carries the message it was made on.</summary>
	private const int MAX_BODY_BYTES = 1024 * 1024;

	/// <summary>The key of the signing secret in the connection.</summary>
	private const string SECRET_KEY = "SigningSecret";

	private const string THROTTLE_SCOPE = "CHAT/SLACK";

	// What follows the acknowledgement: the decision, and then the answer, which is also due when the decision ran out of time
	private static readonly TimeSpan _decisionLimit = TimeSpan.FromSeconds(30);
	private static readonly TimeSpan _answerLimit = TimeSpan.FromSeconds(10);

	private readonly SlackWebhookSignatureScheme _scheme = new();
	private readonly WorkflowWebhookOptions _signature = new();
	private readonly WorkflowChatProviderOptions _settings;
	private readonly WorkflowChatApprovalService _decisions;
	private readonly SlackChatReplyClient _replies;
	private readonly TimeProvider _timeProvider;
	private readonly BoundedBodyReader _bodies;
	private readonly ApiKeyFailureThrottle _throttle;
	private readonly ILogger _logger;

	/// <summary>Initializes a new instance of the <see cref="SlackChatCallback"/> class.</summary>
	/// <param name="settings">The settings of Slack.</param>
	/// <param name="options">The API options, whose API key throttle settings count the refused requests as well.</param>
	/// <param name="decisions">Judges the decisions.</param>
	/// <param name="replies">Sends the answers.</param>
	/// <param name="timeProvider">The clock of the signature, the throttle and the time limits.</param>
	/// <param name="logger">The log of what an operator has to act on.</param>
	public SlackChatCallback(
		WorkflowChatProviderOptions settings,
		WorkflowApiOptions options,
		WorkflowChatApprovalService decisions,
		SlackChatReplyClient replies,
		TimeProvider timeProvider,
		ILogger<SlackChatCallback> logger)
	{
		_settings = settings;
		_decisions = decisions;
		_replies = replies;
		_timeProvider = timeProvider;
		_logger = logger;
		_bodies = new BoundedBodyReader(new WebhookReadLimits(16L * 1024 * 1024, TimeSpan.FromSeconds(10)), timeProvider);
		_throttle = new ApiKeyFailureThrottle(options.Authentication.ApiKeyFailureThrottle, timeProvider);
	}

	/// <summary>Receives the interaction of one request.</summary>
	/// <param name="context">The request.</param>
	/// <returns>A task completing with the answer of the request; nothing once it has been acknowledged.</returns>
	public async Task<IResult> ReceiveAsync(HttpContext context)
	{
		CancellationToken cancellationToken = context.RequestAborted;

		if (!Uri.TryCreate(context.Request.GetEncodedUrl(), UriKind.Absolute, out Uri? url))
		{
			return Refuse(context);
		}

		WorkflowWebhookRequest request = new()
		{
			Headers = context.Request.Headers,
			Url = url,
			Secrets = [],
			ReceivedAt = _timeProvider.GetUtcNow(),
			Hook = _signature,
		};

		// Headers that cannot verify are refused before a secret is read or a body arrives.
		if (!_scheme.CheckHeaders(request))
		{
			return Refuse(context);
		}

		IReadOnlyList<string> secrets = await ReadSecretsAsync(context, cancellationToken).ConfigureAwait(false);
		if (secrets.Count == 0)
		{
			return Refuse(context);
		}

		byte[] body;
		using (BoundedBody read = await _bodies.ReadAsync(context.Request, MAX_BODY_BYTES, unverified: true, cancellationToken).ConfigureAwait(false))
		{
			if (read.Refusal is { } status)
			{
				return TypedResults.Problem(statusCode: status);
			}

			body = read.Bytes;
			if (!_scheme.Verify(request.WithSecrets(secrets).WithBody(body)).IsVerified)
			{
				return Refuse(context);
			}
		}

		if (SlackChatClick.Read(body) is not { } click)
		{
			return TypedResults.Ok();
		}

		context.Response.StatusCode = StatusCodes.Status200OK;
		await context.Response.CompleteAsync().ConfigureAwait(false);

		// Not the token of the request: Slack is done with it once it has the acknowledgement.
		JsonObject answer;
		using (CancellationTokenSource limit = new(_decisionLimit, _timeProvider))
		{
			answer = await ActAsync(context, click, limit.Token).ConfigureAwait(false);
		}

		using (CancellationTokenSource limit = new(_answerLimit, _timeProvider))
		{
			await AnswerAsync(click, answer, limit.Token).ConfigureAwait(false);
		}

		return TypedResults.Empty;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The request is acknowledged already, so a failure can only be told to the user and logged.")]
	private async Task<JsonObject> ActAsync(HttpContext context, SlackChatClick click, CancellationToken cancellationToken)
	{
		try
		{
			WorkflowChatIdentity identity = new(WorkflowChatProvider.Slack, click.UserTeamId, click.UserId);

			// In a channel shared between workspaces the user and the installation name different ones: both have to be allowed.
			WorkflowChatDecision decision = _settings.AllowsTenant(click.InstalledTeamId)
				? await _decisions.DecideAsync(context, identity, click.Card, click.Reason, cancellationToken).ConfigureAwait(false)
				: _decisions.Refuse(identity, click.Card, "the workspace of the installation is not allowed");
			return SlackChatAnswer.For(decision, click);
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			LogDecisionFailed(_logger, click.Card.ApprovalId, exception);
			return SlackChatAnswer.Failed();
		}
	}

	// The address is never logged, and neither is the exception, whose message can hold it.
	private async Task AnswerAsync(SlackChatClick click, JsonObject answer, CancellationToken cancellationToken)
	{
		if (!SlackChatReplyClient.IsResponseAddress(click.ResponseUrl))
		{
			LogNotAnswered(_logger, click.Card.ApprovalId, "the response address is not one of Slack");
			return;
		}

		try
		{
			System.Net.HttpStatusCode status = await _replies.PostAsync(click.ResponseUrl, answer, cancellationToken).ConfigureAwait(false);
			if (status != System.Net.HttpStatusCode.OK)
			{
				LogNotAnswered(_logger, click.Card.ApprovalId, ((int)status).ToString(CultureInfo.InvariantCulture));
			}
		}
		catch (Exception exception) when (exception is HttpRequestException or IOException or OperationCanceledException)
		{
			LogNotAnswered(_logger, click.Card.ApprovalId, exception.GetType().Name);
		}
	}

	private async Task<IReadOnlyList<string>> ReadSecretsAsync(HttpContext context, CancellationToken cancellationToken)
	{
		ConnectionDefinition? connection = await context.RequestServices.GetRequiredService<IConnectionSource>()
			.GetAsync(_settings.Connection, cancellationToken).ConfigureAwait(false);
		IReadOnlyList<string> secrets = connection is null
			? []
			: await context.RequestServices.GetRequiredService<IConnectionSecrets>().ReadRotatingAsync(connection, SECRET_KEY, cancellationToken).ConfigureAwait(false);
		if (!secrets.Any(WebhookSignatures.IsLongEnough))
		{
			LogNoSecret(_logger, _settings.Connection);
			return [];
		}

		return secrets;
	}

	private ProblemHttpResult Refuse(HttpContext context)
	{
		System.Net.IPAddress? address = context.Connection.RemoteIpAddress;
		ApiKeyThrottleDecision decision = _throttle.TryAcquireScope(address, THROTTLE_SCOPE);
		if (!decision.Allowed)
		{
			context.Response.Headers.RetryAfter = Math.Max(1, (long)Math.Ceiling(decision.RetryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
			return TypedResults.Problem(statusCode: StatusCodes.Status429TooManyRequests);
		}

		_throttle.RecordScopeFailure(address, THROTTLE_SCOPE);
		return TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized);
	}

	[LoggerMessage(Level = LogLevel.Warning, Message = "Every Slack request is refused: connection '{Connection}' has no SigningSecret that is long enough.")]
	private static partial void LogNoSecret(ILogger logger, string connection);

	[LoggerMessage(Level = LogLevel.Error, Message = "A Slack decision on approval '{ApprovalId}' could not be worked on.")]
	private static partial void LogDecisionFailed(ILogger logger, string approvalId, Exception exception);

	[LoggerMessage(Level = LogLevel.Warning, Message = "The answer to a Slack click on approval '{ApprovalId}' was not sent: {Cause}.")]
	private static partial void LogNotAnswered(ILogger logger, string approvalId, string cause);
}
