// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Implements <see cref="IOpsRotaPlusSlackNotificationService"/> using Slack's Web API <c>chat.postMessage</c> endpoint.
/// </summary>
/// <param name="jsonHttpClient">The JSON HTTP client, pre-configured with Slack's API base address.</param>
/// <param name="slackOptions">Validated Slack configuration options, including the bot OAuth token.</param>
/// <param name="logger">Logger for diagnostics and error reporting.</param>
/// <param name="redactorProvider">Supplies the redactors that mask recipient identifiers in log messages; <see cref="RedactorProvider.Default"/> when <see langword="null"/>.</param>
/// <remarks>
/// <para>
/// Slack has no official .NET SDK - this class calls <c>chat.postMessage</c> directly via this repo's own
/// <see cref="IJsonHttpClient"/>/<see cref="IHttpClientFactory"/> convention.
/// </para>
/// <para>
/// Unlike the SMS/PhoneCall/Email/Push channels, <c>chat.postMessage</c> always responds <c>200 OK</c> with a JSON
/// body carrying its own <c>ok</c>/<c>error</c> verdict - a genuine, non-exceptional <see langword="false"/> path
/// this interface's own contract documents ("returns false for recoverable failures ... throws for unrecoverable
/// or contract violations"), unlike the other channels where a non-throwing call always means success.
/// </para>
/// </remarks>
/// <seealso cref="OpsRotaPlusSlackOptions"/>
/// <seealso cref="IOpsRotaPlusSlackNotificationService"/>
/// <seealso href="https://api.slack.com/methods/chat.postMessage"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IOpsRotaPlusSlackNotificationService, so it is not actually unused.")]
internal sealed class OpsRotaPlusSlackNotificationService(
	IJsonHttpClient jsonHttpClient,
	OpsRotaPlusSlackOptions slackOptions,
	ILogger<OpsRotaPlusSlackNotificationService>? logger,
	IRedactorProvider? redactorProvider = null
	) : IOpsRotaPlusSlackNotificationService
{
	private readonly IRedactorProvider _redactors = redactorProvider ?? RedactorProvider.Default;

	/// <summary>
	/// Sends a message asynchronously to a Slack channel or user.
	/// </summary>
	/// <param name="channelId">The Slack channel ID or user ID.</param>
	/// <param name="message">The message content to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> if Slack accepted and delivered the message; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="channelId"/> or <paramref name="message"/> is null or empty.</exception>
	/// <exception cref="InvalidOperationException">Thrown if the Slack API is unreachable or returns a non-success HTTP status.</exception>
	/// <remarks>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool sent = await service.SendSlackMessageAsync(&quot;C1234567890&quot;, &quot;OpsRotaPlus: Incident escalated to Tier 2.&quot;);
	/// </code>
	/// </example>
	public async Task<bool> SendSlackMessageAsync(string channelId, string message, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(channelId);
		ArgumentException.ThrowIfNullOrWhiteSpace(message);

		return await OpsRotaPlusTelemetry.MeasureAsync(
			OpsRotaPlusTelemetry.Channels.SLACK,
			OpsRotaPlusTelemetry.Providers.SLACK,
			() => SendSlackMessageCoreAsync(channelId, message, cancellationToken),
			static sent => sent).ConfigureAwait(false);
	}

	private async Task<bool> SendSlackMessageCoreAsync(string channelId, string message, CancellationToken cancellationToken)
	{
		try
		{
			JsonObject requestBody = new()
			{
				["channel"] = channelId,
				["text"] = message,
			};

			Dictionary<string, string> headers = new(StringComparer.Ordinal)
			{
				["Authorization"] = $"Bearer {slackOptions.BotToken}",
			};

			using HttpResponseMessage response = await jsonHttpClient.PostAsync("api/chat.postMessage", requestBody, headers: headers, cancellationToken: cancellationToken).ConfigureAwait(false);
			response.EnsureSuccessStatusCode();

			string responseText = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
			JsonNode? responseBody = JsonNode.Parse(responseText);
			bool ok = responseBody?["ok"]?.GetValue<bool>() ?? false;

			if (!ok)
			{
				string error = responseBody?["error"]?.GetValue<string>() ?? "unknown_error";
				logger?.LogNotificationFailed(_redactors.Redact(Taxonomy.Identifier, channelId), error);
			}

			return ok;
		}
		catch (Exception ex)
		{
			logger?.LogException($"Error sending Slack message to channel {_redactors.Redact(Taxonomy.Identifier, channelId)}", ex);
			throw;
		}
	}
}
