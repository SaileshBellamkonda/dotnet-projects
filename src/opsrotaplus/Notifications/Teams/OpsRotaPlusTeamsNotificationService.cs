// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Implements <see cref="IOpsRotaPlusTeamsNotificationService"/> using a Microsoft Teams "Workflows" webhook.
/// </summary>
/// <param name="httpClient">The HTTP client used to post to whichever webhook URL a channel resolves to.</param>
/// <param name="teamsOptions">Validated Teams configuration options, including the channel-to-webhook-URL mapping.</param>
/// <param name="logger">Logger for diagnostics and error reporting.</param>
/// <param name="redactorProvider">Supplies the redactors that mask recipient identifiers in log messages; <see cref="RedactorProvider.Default"/> when <see langword="null"/>.</param>
/// <remarks>
/// <para>
/// Microsoft's legacy Office 365 Connector incoming webhooks were fully decommissioned in May 2026; this targets
/// the replacement Power Automate "Workflows" webhook instead - still a plain HTTP POST, using the trigger's
/// default simple-text schema (<c>{"text": "..."}</c>), not an Adaptive Card (no interactive buttons/inputs are
/// needed for a plain notification).
/// </para>
/// <para>
/// <b>Deliberately bypasses this repo's usual <c>IJsonHttpClient</c>/Refit convention</b> (unlike Slack, which uses
/// it): each resolved Teams webhook URL is a full, distinct-host URL, and this repo's pinned Refit version
/// (10.0.1) predates Refit's <c>[Url]</c> attribute for absolute-URI overrides (added in Refit 14.0.0) - confirmed
/// by a corruption check that caught the gap: without <c>[Url]</c> support, a Refit catch-all <c>{**path}</c>
/// parameter always resolves relative to <see cref="HttpClient.BaseAddress"/>, silently ignoring any full-URL
/// string passed through it, no matter what the placeholder base address was set to. A directly-injected
/// <see cref="HttpClient"/> has no such limitation for an absolute request URI.
/// </para>
/// <para>
/// Unlike Slack's <c>chat.postMessage</c>, a Workflows webhook reports success/failure purely via HTTP status -
/// there is no structured <c>ok</c>/<c>error</c> response body to inspect. Accordingly this service returns
/// <see langword="true"/> once the webhook accepts the request and lets failures (including an unconfigured
/// <paramref name="teamsOptions"/>-&gt;<see cref="OpsRotaPlusTeamsOptions.ChannelWebhookUrls"/> entry) propagate as
/// exceptions, matching the SMTP/Push channels rather than Slack's.
/// </para>
/// </remarks>
/// <seealso cref="OpsRotaPlusTeamsOptions"/>
/// <seealso cref="IOpsRotaPlusTeamsNotificationService"/>
/// <seealso href="https://learn.microsoft.com/en-us/microsoftteams/platform/webhooks-and-connectors/how-to/add-incoming-webhook"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IOpsRotaPlusTeamsNotificationService, so it is not actually unused.")]
internal sealed class OpsRotaPlusTeamsNotificationService(
	HttpClient httpClient,
	OpsRotaPlusTeamsOptions teamsOptions,
	ILogger<OpsRotaPlusTeamsNotificationService>? logger,
	IRedactorProvider? redactorProvider = null
	) : IOpsRotaPlusTeamsNotificationService
{
	private readonly IRedactorProvider _redactors = redactorProvider ?? RedactorProvider.Default;

	/// <summary>
	/// Sends a message asynchronously to a Microsoft Teams channel.
	/// </summary>
	/// <param name="teamsChannelId">The logical Teams channel identifier, looked up in <see cref="OpsRotaPlusTeamsOptions.ChannelWebhookUrls"/>.</param>
	/// <param name="message">The message content to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> once the webhook accepts the message.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="teamsChannelId"/> or <paramref name="message"/> is null or empty.</exception>
	/// <exception cref="InvalidOperationException">Thrown if <paramref name="teamsChannelId"/> has no configured webhook URL, or the webhook rejects or cannot be reached.</exception>
	/// <remarks>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool sent = await service.SendTeamsMessageAsync(&quot;oncall-alerts&quot;, &quot;OpsRotaPlus: Incident escalated to Tier 2.&quot;);
	/// </code>
	/// </example>
	public async Task<bool> SendTeamsMessageAsync(string teamsChannelId, string message, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(teamsChannelId);
		ArgumentException.ThrowIfNullOrWhiteSpace(message);

		return await OpsRotaPlusTelemetry.MeasureAsync(
			OpsRotaPlusTelemetry.Channels.TEAMS,
			OpsRotaPlusTelemetry.Providers.TEAMS,
			() => SendTeamsMessageCoreAsync(teamsChannelId, message, cancellationToken),
			static sent => sent).ConfigureAwait(false);
	}

	private async Task<bool> SendTeamsMessageCoreAsync(string teamsChannelId, string message, CancellationToken cancellationToken)
	{
		try
		{
			if (teamsOptions.ChannelWebhookUrls is null
				|| !teamsOptions.ChannelWebhookUrls.TryGetValue(teamsChannelId, out string? webhookUrl))
			{
				throw new InvalidOperationException($"No webhook URL configured for Teams channel '{teamsChannelId}'.");
			}

			JsonObject requestBody = new()
			{
				["text"] = message,
			};

			using StringContent content = new(requestBody.ToJsonString(), Encoding.UTF8, "application/json");
			using HttpResponseMessage response = await httpClient.PostAsync(new Uri(webhookUrl, UriKind.Absolute), content, cancellationToken).ConfigureAwait(false);
			response.EnsureSuccessStatusCode();

			return true;
		}
		catch (Exception ex)
		{
			logger?.LogException($"Error sending Teams message to channel {_redactors.Redact(Taxonomy.Identifier, teamsChannelId)}", ex);
			throw;
		}
	}
}
