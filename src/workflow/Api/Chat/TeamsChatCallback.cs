// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api.Chat;

/// <summary>Receives one activity of the Teams bot: verifies it, takes the decision of a click and answers.</summary>
/// <remarks>
/// <para>
/// The token is checked with the scheme of the bot before anything of the request is read, which a disabled authorization
/// does not switch off. The body is then held against the token and the settings: its service address is the one of the
/// token, its channel is Teams and its tenant is allowed. Only the invoke <c>adaptiveCard/action</c> decides anything;
/// every other activity answers <c>200</c>, and an install is logged with its conversation id.
/// </para>
/// <para>
/// A refused request answers <c>401</c>, or <c>403</c> when the signing key does not endorse Teams, or <c>429</c> once its
/// address has been refused too often.
/// </para>
/// </remarks>
internal sealed partial class TeamsChatCallback
{
	/// <summary>The longest body read.</summary>
	private const int MAX_BODY_BYTES = 1024 * 1024;

	private const string THROTTLE_SCOPE = "CHAT/TEAMS";

	private static readonly TimeSpan _decisionLimit = TimeSpan.FromSeconds(30);

	private readonly WorkflowChatProviderOptions _settings;
	private readonly WorkflowChatApprovalService _decisions;
	private readonly TimeProvider _timeProvider;
	private readonly BoundedBodyReader _bodies;
	private readonly ChatRefusals _refusals;
	private readonly ILogger _logger;

	/// <summary>Initializes a new instance of the <see cref="TeamsChatCallback"/> class.</summary>
	/// <param name="settings">The settings of Teams.</param>
	/// <param name="options">The API options, whose API key throttle settings count the refused requests as well.</param>
	/// <param name="decisions">Judges the decisions.</param>
	/// <param name="timeProvider">The clock of the throttle and the time limits.</param>
	/// <param name="logger">The log of what an operator has to act on.</param>
	public TeamsChatCallback(
		WorkflowChatProviderOptions settings,
		WorkflowApiOptions options,
		WorkflowChatApprovalService decisions,
		TimeProvider timeProvider,
		ILogger<TeamsChatCallback> logger)
	{
		_settings = settings;
		_decisions = decisions;
		_timeProvider = timeProvider;
		_logger = logger;
		_bodies = new BoundedBodyReader(new WebhookReadLimits(16L * 1024 * 1024, TimeSpan.FromSeconds(10)), timeProvider);
		_refusals = new ChatRefusals(options, THROTTLE_SCOPE, timeProvider);
	}

	/// <summary>Receives the activity of one request.</summary>
	/// <param name="context">The request.</param>
	/// <returns>A task completing with the answer of the request.</returns>
	public async Task<IResult> ReceiveAsync(HttpContext context)
	{
		CancellationToken cancellationToken = context.RequestAborted;

		AuthenticateResult token = await context.AuthenticateAsync(WorkflowChatSchemes.TEAMS).ConfigureAwait(false);
		if (!token.Succeeded)
		{
			return _refusals.Refuse(context);
		}

		if (!TeamsBotTokenScheme.EndorsesTeams(token))
		{
			LogRefused(_logger, "the signing key does not endorse Teams");
			return _refusals.Refuse(context, StatusCodes.Status403Forbidden);
		}

		TeamsChatActivity? activity;
		// The body is not signed, so it counts against the budget of requests not verified yet.
		using (BoundedBody read = await _bodies.ReadAsync(context.Request, MAX_BODY_BYTES, unverified: true, cancellationToken).ConfigureAwait(false))
		{
			if (read.Refusal is { } status)
			{
				return TypedResults.Problem(statusCode: status);
			}

			activity = TeamsChatActivity.Read(read.Bytes);
		}

		if (activity is null || !IsServiceUrlOfToken(token.Principal, activity.ServiceUrl))
		{
			LogRefused(_logger, "the activity is not the one of the token");
			return _refusals.Refuse(context);
		}

		if (!string.Equals(activity.ChannelId, TeamsBotTokenScheme.CHANNEL, StringComparison.Ordinal))
		{
			LogRefused(_logger, "the activity is not of Teams");
			return _refusals.Refuse(context);
		}

		if (activity.TenantId is not { } tenantId || !_settings.AllowsTenant(tenantId))
		{
			LogRefused(_logger, "the tenant of the activity is not allowed");
			return _refusals.Refuse(context);
		}

		if (activity.IsInstall && IsLoggable(activity.ConversationId))
		{
			LogInstalled(_logger, activity.ConversationId, tenantId);
		}

		if (!activity.IsCardAction)
		{
			return TypedResults.Ok();
		}

		if (activity.Click is not { } click)
		{
			return TeamsChatAnswer.Unreadable();
		}

		// Not the token of the request: a decision that was started is finished also when Teams stops waiting for it.
		using CancellationTokenSource limit = new(_decisionLimit, _timeProvider);
		return await ActAsync(context, new WorkflowChatIdentity(WorkflowChatProvider.Teams, tenantId, activity.UserId), click, limit.Token).ConfigureAwait(false);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Teams shows the user what the answer says, so a failure is told to them and logged.")]
	private async Task<IResult> ActAsync(HttpContext context, WorkflowChatIdentity identity, TeamsChatClick click, CancellationToken cancellationToken)
	{
		try
		{
			WorkflowChatDecision decision = await _decisions.DecideAsync(context, identity, click.Card, click.Reason, cancellationToken).ConfigureAwait(false);
			return TeamsChatAnswer.For(decision, click);
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			LogDecisionFailed(_logger, click.Card.ApprovalId, exception);
			return TeamsChatAnswer.Failed();
		}
	}

	// An id that could not be one is not worth a line that it could break
	private static bool IsLoggable([NotNullWhen(true)] string? conversationId)
		=> conversationId is { Length: > 0 and <= 512 } && !conversationId.Any(char.IsControl);

	// Compared as Microsoft's Bot Framework SDK compares them
	private static bool IsServiceUrlOfToken(ClaimsPrincipal principal, string? serviceUrl)
		=> principal.FindAll(TeamsBotTokenScheme.SERVICE_URL_CLAIM).ToArray() is [{ Value: { Length: > 0 } claimed }]
			&& string.Equals(claimed, serviceUrl, StringComparison.OrdinalIgnoreCase);

	[LoggerMessage(Level = LogLevel.Warning, Message = "A request of the Bot Connector was refused because {Cause}.")]
	private static partial void LogRefused(ILogger logger, string cause);

	[LoggerMessage(Level = LogLevel.Information, Message = "The Teams app was installed in conversation '{ConversationId}' of tenant '{TenantId}'.")]
	private static partial void LogInstalled(ILogger logger, string conversationId, string tenantId);

	[LoggerMessage(Level = LogLevel.Error, Message = "A Teams decision on approval '{ApprovalId}' could not be worked on.")]
	private static partial void LogDecisionFailed(ILogger logger, string approvalId, Exception exception);
}
