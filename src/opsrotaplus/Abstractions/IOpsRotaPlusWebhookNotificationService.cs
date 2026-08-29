// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Defines a contract for sending webhook notifications within the OpsRotaPlus domain.
/// </summary>
/// <remarks>
/// <para>
/// Abstracts webhook dispatch for integration with HTTP-based endpoints, custom gateways, or third-party notification systems.
/// </para>
/// <para>
/// Key capabilities:
/// <list type="bullet">
///   <item>Asynchronous methods with cancellation support</item>
///   <item>Secure transmission (HTTPS) and authentication</item>
///   <item>Audit logging and delivery status tracking</item>
/// </list>
/// </para>
/// <para>
/// The caller supplies the URL, which can reach any address the host can reach. An application that forwards URLs it does not trust must
/// limit them with the restrictions its implementation offers.
/// </para>
/// <para>
/// <b>Example usage:</b>
/// <code>
/// bool sent = await service.SendWebhookAsync(&quot;https://example.com/webhook&quot;, &quot;&quot;&quot;{ &quot;event&quot;: &quot;triggered&quot; }&quot;&quot;&quot;);
/// // sent will be false if delivery fails or is rejected by the endpoint
/// </code>
/// </para>
/// </remarks>
public interface IOpsRotaPlusWebhookNotificationService
{
	/// <summary>
	/// Sends a webhook notification asynchronously to the specified endpoint.
	/// </summary>
	/// <param name="webhookUrl">The webhook endpoint URL as a string.</param>
	/// <param name="payload">The payload to send as a string (usually JSON).</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <c>true</c> if the webhook was sent successfully; otherwise, <c>false</c>.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="webhookUrl"/> or <paramref name="payload"/> is null or empty.</exception>
	/// <exception cref="InvalidOperationException">
	/// Thrown if the implementation is configured to refuse the URL, for example because of its scheme or its host.
	/// </exception>
	/// <exception cref="HttpRequestException">Thrown if the webhook cannot be sent due to HTTP errors or connectivity issues.</exception>
	/// <remarks>
	/// Implementations should handle HTTP delivery, error reporting, and ensure compliance with webhook endpoint requirements.
	/// The method is asynchronous, supports cancellation, and returns a boolean indicating success or failure.
	/// Delivery guarantees and error handling should be documented by the implementation.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool sent = await service.SendWebhookAsync(&quot;https://example.com/webhook&quot;, &quot;&quot;&quot;{ &quot;event&quot;: &quot;triggered&quot; }&quot;&quot;&quot;);
	/// </code>
	/// </example>
	/// <seealso href="https://learn.microsoft.com/en-us/aspnet/core/web-api/?view=aspnetcore-7.0#webhooks"/>
	/// <seealso href="https://developer.mozilla.org/en-US/docs/Web/HTTP/Methods/POST"/>
	[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "webhookUrl is intentionally a string to allow for flexible endpoint specification, including non-absolute, environment-specific, or templated URLs. This design supports multi-tenant, dynamic, and externalized configuration scenarios where strict Uri types would be too restrictive.")]
	Task<bool> SendWebhookAsync(string webhookUrl, string payload, CancellationToken cancellationToken = default);
}
