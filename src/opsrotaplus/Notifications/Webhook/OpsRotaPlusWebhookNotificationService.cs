// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Implements <see cref="IOpsRotaPlusWebhookNotificationService"/> as a generic HTTP POST to a caller-supplied URL.
/// </summary>
/// <param name="httpClient">The HTTP client used to post to whichever URL the caller supplies.</param>
/// <param name="logger">Logger for diagnostics and error reporting.</param>
/// <param name="redactorProvider">Supplies the redactors that mask recipient identifiers in log messages; <see cref="RedactorProvider.Default"/> when <see langword="null"/>.</param>
/// <param name="webhookOptions">The restrictions on the URLs; the defaults (<c>https</c> only, any host) when <see langword="null"/>.</param>
/// <remarks>
/// <para>
/// The caller supplies the URL, so a host that forwards URLs it does not trust is open to server-side request forgery. Loopback and private
/// network addresses are not blocked, because DNS rebinding makes address filtering unreliable: such a host must set
/// <see cref="OpsRotaPlusWebhookOptions.AllowedHosts"/>.
/// </para>
/// <para>
/// Deliberately uses a plain, directly <see cref="IHttpClientFactory"/>-created <see cref="HttpClient"/> rather
/// than this repo's usual <c>IJsonHttpClient</c>/Refit convention, matching <c>OpsRotaPlusTeamsNotificationService</c>'s
/// verified rationale: <paramref name="httpClient"/> here has no fixed <see cref="HttpClient.BaseAddress"/> at
/// all, since <see cref="SendWebhookAsync(string, string, CancellationToken)"/>'s target URL is a fresh,
/// caller-supplied value on every call, not a per-registration setting - an even stronger case against a
/// Refit-generated client than Teams' per-channel (but still fixed-at-registration) webhook URLs, since Refit
/// requires <see cref="HttpClient.BaseAddress"/> to be set regardless of whether the specific method used
/// resolves relative to it.
/// </para>
/// <para>
/// <c>payload</c> is sent as-is with an <c>application/json</c> content type, matching the interface's
/// own documented "usually JSON" contract and example; this service performs no JSON validation or transformation
/// of its own.
/// </para>
/// <para>
/// A generic webhook endpoint reports success/failure purely via HTTP status - there is no structured response
/// body this service can assume any specific shape for. Accordingly it returns <see langword="true"/> once the
/// endpoint accepts the request and lets failures propagate as exceptions, matching SMTP/Push/Teams rather than
/// Slack's structured <c>ok</c>/<c>error</c> body.
/// </para>
/// </remarks>
/// <seealso cref="IOpsRotaPlusWebhookNotificationService"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IOpsRotaPlusWebhookNotificationService, so it is not actually unused.")]
internal sealed class OpsRotaPlusWebhookNotificationService(
	HttpClient httpClient,
	ILogger<OpsRotaPlusWebhookNotificationService>? logger,
	IRedactorProvider? redactorProvider = null,
	OpsRotaPlusWebhookOptions? webhookOptions = null
	) : IOpsRotaPlusWebhookNotificationService
{
	private readonly IRedactorProvider _redactors = redactorProvider ?? RedactorProvider.Default;

	private readonly OpsRotaPlusWebhookOptions _options = webhookOptions ?? new();

	/// <summary>
	/// Sends a webhook notification asynchronously to the specified endpoint.
	/// </summary>
	/// <param name="webhookUrl">The webhook endpoint URL as a string.</param>
	/// <param name="payload">The payload to send as a string (usually JSON).</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> once the endpoint accepts the request.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="webhookUrl"/> or <paramref name="payload"/> is null or empty.</exception>
	/// <exception cref="UriFormatException">Thrown if <paramref name="webhookUrl"/> is not a well-formed absolute HTTP(S) URI; the message does not repeat the URL, which often carries a secret token.</exception>
	/// <exception cref="InvalidOperationException">
	/// Thrown if <see cref="OpsRotaPlusWebhookOptions.RequireHttps"/> refuses the scheme of <paramref name="webhookUrl"/> or
	/// <see cref="OpsRotaPlusWebhookOptions.AllowedHosts"/> does not list its host; the message does not repeat the URL.
	/// </exception>
	/// <exception cref="HttpRequestException">Thrown if the request fails or the endpoint answers with a status that is not a success.</exception>
	/// <remarks>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool sent = await service.SendWebhookAsync(&quot;https://example.com/webhook&quot;, &quot;&quot;&quot;{ &quot;event&quot;: &quot;triggered&quot; }&quot;&quot;&quot;);
	/// </code>
	/// </example>
	public async Task<bool> SendWebhookAsync(string webhookUrl, string payload, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(webhookUrl);
		ArgumentException.ThrowIfNullOrWhiteSpace(payload);

		return await OpsRotaPlusTelemetry.MeasureAsync(
			OpsRotaPlusTelemetry.Channels.WEBHOOK,
			OpsRotaPlusTelemetry.Providers.WEBHOOK,
			() => SendWebhookCoreAsync(webhookUrl, payload, cancellationToken),
			static sent => sent).ConfigureAwait(false);
	}

	private async Task<bool> SendWebhookCoreAsync(string webhookUrl, string payload, CancellationToken cancellationToken)
	{
		try
		{
			// Uri's own UriKind.Absolute parsing is not a reliable absolute-HTTP(S) check: a POSIX-style path like
			// "/relative/path" parses as a valid file: URI on Linux (though not on Windows), which would otherwise
			// surface as a NotSupportedException from HttpClient instead of the documented UriFormatException.
			if (!Uri.TryCreate(webhookUrl, UriKind.Absolute, out Uri? webhookUri)
				|| (webhookUri.Scheme != Uri.UriSchemeHttp && webhookUri.Scheme != Uri.UriSchemeHttps))
			{
				// The message never carries the URL: webhook URLs often embed a secret token, and this message is logged.
				throw new UriFormatException("The webhook URL is not a well-formed absolute HTTP(S) URI.");
			}

			if (_options.RequireHttps && webhookUri.Scheme != Uri.UriSchemeHttps)
			{
				throw new InvalidOperationException(
					$"The webhook URL does not use https. Set {nameof(OpsRotaPlusWebhookOptions)}.{nameof(OpsRotaPlusWebhookOptions.RequireHttps)} to false to allow http.");
			}

			if (!IsAllowedHost(webhookUri.IdnHost))
			{
				throw new InvalidOperationException(
					$"The host of the webhook URL is not listed in {nameof(OpsRotaPlusWebhookOptions)}.{nameof(OpsRotaPlusWebhookOptions.AllowedHosts)}. List the host there, or '*' to allow any host.");
			}

			using StringContent content = new(payload, Encoding.UTF8, "application/json");
			using HttpResponseMessage response = await httpClient.PostAsync(webhookUri, content, cancellationToken).ConfigureAwait(false);
			response.EnsureSuccessStatusCode();

			return true;
		}
		catch (Exception ex)
		{
			logger?.LogException($"Error sending webhook to {_redactors.Redact(Taxonomy.WebhookUrl, webhookUrl)}", ex);
			throw;
		}
	}

	/// <summary>Tells whether the allow-list lets the adapter post to <paramref name="host"/>.</summary>
	/// <param name="host">The host of the URL, in its ASCII form.</param>
	/// <returns><see langword="true"/> when the list names the host, has a <c>*.</c> entry for a parent domain of it, or has the entry <c>*</c>.</returns>
	private bool IsAllowedHost(string host)
		=> _options.AllowedHosts.Any(allowed => allowed == "*"
			|| (allowed.Length > 2 && allowed.StartsWith("*.", StringComparison.Ordinal)
				? host.Length >= allowed.Length && host.EndsWith(allowed[1..], StringComparison.OrdinalIgnoreCase)
				: string.Equals(host, allowed, StringComparison.OrdinalIgnoreCase)));
}
