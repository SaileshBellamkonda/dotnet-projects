// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Api;

/// <content>The chat approval routes.</content>
public static partial class WorkflowApiEndpointRouteBuilderExtensions
{
	/// <summary>
	/// Maps the callback routes of the chat services set with
	/// <see cref="WorkflowApiServiceCollectionExtensions.AddWorkflowChatApprovals"/>: <c>POST {prefix}/chat/slack</c> for
	/// Slack and <c>POST {prefix}/chat/teams</c> for Teams. Opt-in: without this call no approval is decided from chat.
	/// </summary>
	/// <param name="app">The built application to map onto.</param>
	/// <returns><paramref name="app"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="app"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException"><c>AddWorkflowChatApprovals</c> was not called.</exception>
	/// <remarks>
	/// <strong>Call after <see cref="MapWorkflowApi"/></strong>, for its exception handling and status code pages. Each task
	/// hub needs the store and the approval client, as the approval routes do.
	/// <para>
	/// A route asks for no credential of this API, also under a fallback policy: the handler checks the signature of Slack and
	/// the Bot Connector token of Teams, and <see cref="WorkflowApiAuthenticationOptions.DisableAuthorization"/> does not
	/// switch those checks off. Refused requests are counted per client address under
	/// <see cref="WorkflowApiAuthenticationOptions.ApiKeyFailureThrottle"/>; past the limit they answer 429. Who may then
	/// decide is judged as for <see cref="MapWorkflowApprovalApi"/>, for the user an <see cref="IWorkflowChatUserMapper"/>
	/// gives.
	/// </para>
	/// </remarks>
	public static WebApplication MapWorkflowChatApprovalApi(this WebApplication app)
	{
		ArgumentNullException.ThrowIfNull(app);

		WorkflowApiOptions apiOptions = app.Services.GetRequiredService<WorkflowApiOptions>();
		WorkflowChatApprovalOptions options = app.Services.GetRequiredService<WorkflowChatApprovalOptions>();

		RouteGroupBuilder chat = app
			.MapGroup($"{apiOptions.RoutePrefix.TrimEnd('/')}/chat")
			.WithTags("WorkflowChatApprovals");

		if (options.Slack is { } slack)
		{
			chat.MapSlackChatEndpoint(new SlackChatCallback(
				slack,
				apiOptions,
				app.Services.GetRequiredService<WorkflowChatApprovalService>(),
				app.Services.GetRequiredService<SlackChatReplyClient>(),
				app.Services.GetService<TimeProvider>() ?? TimeProvider.System,
				app.Services.GetRequiredService<ILogger<SlackChatCallback>>()));
		}

		if (options.Teams is { } teams)
		{
			chat.MapTeamsChatEndpoint(new TeamsChatCallback(
				teams,
				apiOptions,
				app.Services.GetRequiredService<WorkflowChatApprovalService>(),
				app.Services.GetService<TimeProvider>() ?? TimeProvider.System,
				app.Services.GetRequiredService<ILogger<TeamsChatCallback>>()));
		}

		return app;
	}
}
