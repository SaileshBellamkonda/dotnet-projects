// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Api;

/// <content>The webhook route.</content>
public static partial class WorkflowApiEndpointRouteBuilderExtensions
{
	/// <summary>
	/// Maps the webhook route, <c>POST {prefix}/{taskHub}/webhooks/{hook}</c>, for the hooks of
	/// <see cref="WorkflowApiOptions.Webhooks"/>. Opt-in: without this call the API receives no webhook.
	/// </summary>
	/// <param name="app">The built application to map onto.</param>
	/// <returns><paramref name="app"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="app"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// A hook names an unknown scheme or a secret header in its allow list, or the host has hooks and no connection services.
	/// </exception>
	/// <remarks>
	/// <strong>Call after <see cref="MapWorkflowApi"/></strong>, for its exception handling and status code pages.
	/// <para>
	/// The route asks for no credential of this API, also under a fallback policy: the signature or token of the sender is
	/// checked by the receiver, and <see cref="WorkflowApiAuthenticationOptions.DisableAuthorization"/> does not switch that
	/// check off. Refused deliveries are counted per client address and hook under
	/// <see cref="WorkflowApiAuthenticationOptions.ApiKeyFailureThrottle"/>; past the limit they answer 429, while a delivery that
	/// verifies is still served. The bodies of signed deliveries that are not verified yet share 64 MiB and have 30 seconds to
	/// arrive. Each hook needs the store and client of its task hub, as the control routes do.
	/// </para>
	/// </remarks>
	public static WebApplication MapWorkflowWebhookApi(this WebApplication app)
	{
		ArgumentNullException.ThrowIfNull(app);

		WorkflowApiOptions apiOptions = app.Services.GetRequiredService<WorkflowApiOptions>();

		// Built here, so a host with a hook that cannot be served does not start.
		WebhookReceiver receiver = new(
			app.Services.GetRequiredService<WebhookHooks>(),
			apiOptions,
			app.Services.GetService<TimeProvider>() ?? TimeProvider.System,
			app.Services.GetService<WebhookReadLimits>() ?? WebhookReadLimits.Default,
			app.Services.GetRequiredService<ILogger<WebhookReceiver>>());

		RouteGroupBuilder webhooks = app
			.MapGroup($"{apiOptions.RoutePrefix.TrimEnd('/')}/{{taskHub}}")
			.WithTags("WorkflowWebhooks")
			.WithMetadata(RawRouteValuesMarker.Instance);

		webhooks.AnswerDeletedHubAsNotFound();
		webhooks.MapWebhookEndpoints(receiver);

		return app;
	}
}
