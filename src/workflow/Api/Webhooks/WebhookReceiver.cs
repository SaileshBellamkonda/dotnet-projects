// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Text.Json;

using GoldBull.Connections;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Api.Webhooks;

/// <summary>
/// Receives one delivery: verifies and reads it, then carries out the action of its hook.
/// </summary>
/// <remarks>
/// The order matters. Headers that cannot verify are refused before a secret is read or a body arrives. A token is checked
/// before the body is read; a signature needs the body, which is bounded before it is hashed. Nothing of a delivery is acted
/// on, and no detail of it is answered, before the sender is verified. The throttle only changes the answer of a refused
/// delivery, so that refused requests from an address cannot shut out a sender that signs correctly from the same one.
/// </remarks>
internal sealed partial class WebhookReceiver
{
	/// <summary>The longest part of a hook name from the route that names a throttle counter.</summary>
	private const int MAX_SCOPE_LENGTH = 64;

	/// <summary>
	/// The deepest body accepted. The delivery and the relay wrap the body in further objects, and all of it has to stay below the
	/// 64 levels that the engine reads.
	/// </summary>
	private const int MAX_BODY_DEPTH = 60;

	private readonly WebhookHooks _hooks;

	private readonly TimeProvider _timeProvider;

	private readonly BoundedBodyReader _bodies;

	private readonly ILogger _logger;

	private readonly ApiKeyFailureThrottle _throttle;

	/// <summary>The hooks already reported for a secret that is too short.</summary>
	private readonly ConcurrentDictionary<string, byte> _reportedShortSecrets = new(StringComparer.Ordinal);

	/// <summary>Initializes a new instance of the <see cref="WebhookReceiver"/> class.</summary>
	/// <param name="hooks">The configured hooks.</param>
	/// <param name="options">The API options, whose API key throttle settings count the refused deliveries as well.</param>
	/// <param name="timeProvider">The clock of the tolerance, the windows, the throttle and the time a body has.</param>
	/// <param name="limits">What deliveries that are not verified yet may cost.</param>
	/// <param name="logger">The log of refusals an operator has to act on.</param>
	public WebhookReceiver(WebhookHooks hooks, WorkflowApiOptions options, TimeProvider timeProvider, WebhookReadLimits limits, ILogger<WebhookReceiver> logger)
	{
		_hooks = hooks;
		_logger = logger;
		_bodies = new BoundedBodyReader(limits, timeProvider);
		_timeProvider = timeProvider;
		_throttle = new ApiKeyFailureThrottle(options.Authentication.ApiKeyFailureThrottle, timeProvider);
	}

	/// <summary>Receives the delivery of one request.</summary>
	/// <param name="context">The request.</param>
	/// <param name="taskHub">The task hub the route names.</param>
	/// <param name="hookName">The hook the route names.</param>
	/// <returns>A task completing with the answer.</returns>
	public async Task<IResult> ReceiveAsync(HttpContext context, string taskHub, string hookName)
	{
		CancellationToken cancellationToken = context.RequestAborted;

		IResult Refuse()
		{
			System.Net.IPAddress? address = context.Connection.RemoteIpAddress;

			// The requested name, known or not, so that the answers of the throttle do not tell which hooks exist.
			string scope = hookName[..Math.Min(hookName.Length, MAX_SCOPE_LENGTH)].ToUpperInvariant();
			ApiKeyThrottleDecision decision = _throttle.TryAcquireScope(address, scope);
			if (!decision.Allowed)
			{
				context.Response.Headers.RetryAfter = Math.Max(1, (long)Math.Ceiling(decision.RetryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
				return TypedResults.Problem(statusCode: StatusCodes.Status429TooManyRequests);
			}

			_throttle.RecordScopeFailure(address, scope);
			return TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized);
		}

		// A hook of another hub answers as an unknown one.
		if (!_hooks.TryGet(hookName, out WebhookHook? hook) || !string.Equals(hook.Options.TaskHub, taskHub, StringComparison.Ordinal))
		{
			return Refuse();
		}

		if (!Uri.TryCreate(context.Request.GetEncodedUrl(), UriKind.Absolute, out Uri? url))
		{
			return Refuse();
		}

		DateTimeOffset receivedAt = _timeProvider.GetUtcNow();
		WorkflowWebhookRequest request = new()
		{
			Headers = context.Request.Headers,
			Url = url,
			Secrets = [],
			ReceivedAt = receivedAt,
			Hook = hook.Options,
		};
		if (!hook.CheckHeaders(request))
		{
			return Refuse();
		}

		IReadOnlyList<string> secrets = await _hooks.Secrets!.ReadRotatingAsync(hook.SecretDefinition, "Secret", cancellationToken).ConfigureAwait(false);
		ReportShortSecrets(hook, secrets);
		request = request.WithSecrets(secrets);

		if (hook.Scheme.VerifiesHeadersOnly && !hook.Verify(request).IsVerified)
		{
			return Refuse();
		}

		Received received = await ReceiveBodyAsync(context.Request, hook, request, cancellationToken).ConfigureAwait(false);
		switch (received.Refusal)
		{
			case StatusCodes.Status401Unauthorized:
				return Refuse();
			case StatusCodes.Status503ServiceUnavailable:
				context.Response.Headers.RetryAfter = "1";
				return TypedResults.Problem("Too many unverified deliveries are arriving.", statusCode: StatusCodes.Status503ServiceUnavailable);
			case { } status:
				return TypedResults.Problem(statusCode: status);
			default:
				break;
		}

		if (!TryParseJson(received.Body, out JsonNode? json))
		{
			return TypedResults.Problem("The body is not JSON.", statusCode: StatusCodes.Status415UnsupportedMediaType);
		}

		return await ActAsync(context, taskHub, hook, new Delivery(json, received.Identity, receivedAt), cancellationToken).ConfigureAwait(false);
	}

	private void ReportShortSecrets(WebhookHook hook, IReadOnlyList<string> secrets)
	{
		if (hook.Scheme is IWebhookSecretRule rule && !secrets.All(rule.Accepts) && _reportedShortSecrets.TryAdd(hook.Name, 0))
		{
			LogShortSecret(_logger, hook.Name, rule.Requirement);
		}
	}

	[LoggerMessage(Level = LogLevel.Warning, Message = "Webhook '{Hook}' ignores a secret that is too short: it needs {Requirement}.")]
	private static partial void LogShortSecret(ILogger logger, string hook, string requirement);

	/// <summary>Parses a body that is empty or JSON.</summary>
	private static bool TryParseJson(ReadOnlySpan<byte> body, out JsonNode? json)
	{
		json = null;
		if (body.IsEmpty)
		{
			return true;
		}

		try
		{
			// A repeated name would leave the workflow and the expressions to pick different values.
			json = JsonNode.Parse(WebhookLoneSurrogates.Replace(body), documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = MAX_BODY_DEPTH });
			return true;
		}
		catch (JsonException)
		{
			return false;
		}
	}

	/// <summary>One verified delivery.</summary>
	/// <param name="Body">The parsed body.</param>
	/// <param name="Identity">What the delivery key is computed over.</param>
	/// <param name="ReceivedAt">When it arrived.</param>
	private sealed record Delivery(JsonNode? Body, ReadOnlyMemory<byte> Identity, DateTimeOffset ReceivedAt);
}
