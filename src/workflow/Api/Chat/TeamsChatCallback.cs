// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api.Chat;

/// <summary>Receives one activity of the Teams bot and verifies who sent it.</summary>
/// <remarks>
/// <para>
/// The token is checked with the scheme of the bot before anything of the request is read, which a disabled authorization
/// does not switch off. The body is then held against the token and the settings: its service address is the one of the
/// token, its channel is Teams and its tenant is allowed.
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

	private readonly WorkflowChatProviderOptions _settings;
	private readonly BoundedBodyReader _bodies;
	private readonly ChatRefusals _refusals;
	private readonly ILogger _logger;

	/// <summary>Initializes a new instance of the <see cref="TeamsChatCallback"/> class.</summary>
	/// <param name="settings">The settings of Teams.</param>
	/// <param name="options">The API options, whose API key throttle settings count the refused requests as well.</param>
	/// <param name="timeProvider">The clock of the throttle and the time limits.</param>
	/// <param name="logger">The log of what an operator has to act on.</param>
	public TeamsChatCallback(
		WorkflowChatProviderOptions settings,
		WorkflowApiOptions options,
		TimeProvider timeProvider,
		ILogger<TeamsChatCallback> logger)
	{
		_settings = settings;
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

		// The body is not signed, so it counts against the budget of requests not verified yet.
		using BoundedBody read = await _bodies.ReadAsync(context.Request, MAX_BODY_BYTES, unverified: true, cancellationToken).ConfigureAwait(false);
		if (read.Refusal is { } status)
		{
			return TypedResults.Problem(statusCode: status);
		}

		if (TeamsChatActivity.Read(read.Bytes) is not { } activity || !IsServiceUrlOfToken(token.Principal, activity.ServiceUrl))
		{
			LogRefused(_logger, "the activity is not the one of the token");
			return _refusals.Refuse(context);
		}

		if (!string.Equals(activity.ChannelId, TeamsBotTokenScheme.CHANNEL, StringComparison.Ordinal))
		{
			LogRefused(_logger, "the activity is not of Teams");
			return _refusals.Refuse(context);
		}

		if (!_settings.AllowsTenant(activity.TenantId))
		{
			LogRefused(_logger, "the tenant of the activity is not allowed");
			return _refusals.Refuse(context);
		}

		return TypedResults.Ok();
	}

	// Compared as Microsoft's Bot Framework SDK compares them
	private static bool IsServiceUrlOfToken(ClaimsPrincipal principal, string? serviceUrl)
		=> principal.FindAll(TeamsBotTokenScheme.SERVICE_URL_CLAIM).ToArray() is [{ Value: { Length: > 0 } claimed }]
			&& string.Equals(claimed, serviceUrl, StringComparison.OrdinalIgnoreCase);

	[LoggerMessage(Level = LogLevel.Warning, Message = "A request of the Bot Connector was refused because {Cause}.")]
	private static partial void LogRefused(ILogger logger, string cause);
}
