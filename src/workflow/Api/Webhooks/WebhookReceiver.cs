// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text.Json;

using GoldBull.Connections;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Api.Webhooks;

/// <summary>
/// Receives one delivery: throttles, verifies and reads it, then carries out the action of its hook.
/// </summary>
/// <remarks>
/// The order matters. Nothing of a delivery is acted on, and no detail of it is answered, before the sender is verified. A
/// token is checked before the body is read; a signature needs the body, which is bounded before it is hashed.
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

	private readonly ILogger _logger;

	private readonly ApiKeyFailureThrottle _throttle;

	/// <summary>Initializes a new instance of the <see cref="WebhookReceiver"/> class.</summary>
	/// <param name="hooks">The configured hooks.</param>
	/// <param name="options">The API options, whose API key throttle settings bound the failed deliveries as well.</param>
	/// <param name="timeProvider">The clock of the tolerance, the windows and the throttle.</param>
	/// <param name="logger">The log of refusals an operator has to act on.</param>
	public WebhookReceiver(WebhookHooks hooks, WorkflowApiOptions options, TimeProvider timeProvider, ILogger<WebhookReceiver> logger)
	{
		_hooks = hooks;
		_logger = logger;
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
		System.Net.IPAddress? address = context.Connection.RemoteIpAddress;

		// The requested name, known or not, so that the answers of the throttle do not tell which hooks exist.
		string scope = hookName[..Math.Min(hookName.Length, MAX_SCOPE_LENGTH)].ToUpperInvariant();
		ApiKeyThrottleDecision decision = _throttle.TryAcquireScope(address, scope);
		if (!decision.Allowed)
		{
			context.Response.Headers.RetryAfter = Math.Max(1, (long)Math.Ceiling(decision.RetryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
			return TypedResults.Problem(statusCode: StatusCodes.Status429TooManyRequests);
		}

		IResult Refuse()
		{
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

		IReadOnlyList<string> secrets = await _hooks.Secrets!.ReadRotatingAsync(hook.SecretDefinition, "Secret", cancellationToken).ConfigureAwait(false);
		DateTimeOffset receivedAt = _timeProvider.GetUtcNow();
		WorkflowWebhookRequest request = new()
		{
			Headers = context.Request.Headers,
			Url = url,
			Secrets = secrets,
			ReceivedAt = receivedAt,
			Hook = hook.Options,
		};

		bool headersOnly = hook.Scheme.VerifiesHeadersOnly;
		if (headersOnly && !hook.Verify(request).IsVerified)
		{
			return Refuse();
		}

		if (await ReadBodyAsync(context.Request, hook.Options.MaxBodyBytes, cancellationToken).ConfigureAwait(false) is not { } body)
		{
			return TypedResults.Problem(statusCode: StatusCodes.Status413PayloadTooLarge);
		}

		ReadOnlyMemory<byte> signedContent = body;
		if (!headersOnly)
		{
			WorkflowWebhookVerification verification = hook.Verify(request.WithBody(body));
			if (!verification.IsVerified)
			{
				return Refuse();
			}

			signedContent = verification.SignedContent;
		}

		if (!TryParseJson(body, out JsonNode? json))
		{
			return TypedResults.Problem("The body is not JSON.", statusCode: StatusCodes.Status415UnsupportedMediaType);
		}

		return await ActAsync(context, taskHub, hook, new Delivery(json, signedContent, receivedAt), cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Reads the body up to the limit of the hook.</summary>
	/// <returns>A task completing with the body, or <see langword="null"/> when it is longer than the limit.</returns>
	private static async Task<byte[]?> ReadBodyAsync(HttpRequest request, int limit, CancellationToken cancellationToken)
	{
		// A declared length is refused without reading; a chunked body is counted while it arrives.
		if (request.ContentLength > limit)
		{
			return null;
		}

		using MemoryStream collected = new();
		byte[] buffer = ArrayPool<byte>.Shared.Rent(16 * 1024);
		try
		{
			int read;
			while ((read = await request.Body.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
			{
				if (collected.Length + read > limit)
				{
					return null;
				}

				await collected.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
			}
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(buffer);
		}

		return collected.ToArray();
	}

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
			json = JsonNode.Parse(body, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = MAX_BODY_DEPTH });
			return true;
		}
		catch (JsonException)
		{
			return false;
		}
	}

	/// <summary>One verified delivery.</summary>
	/// <param name="Body">The parsed body.</param>
	/// <param name="SignedContent">What the delivery key is computed over.</param>
	/// <param name="ReceivedAt">When it arrived.</param>
	private sealed record Delivery(JsonNode? Body, ReadOnlyMemory<byte> SignedContent, DateTimeOffset ReceivedAt);
}
