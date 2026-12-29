// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace GoldBull.Workflow.Api.Chat;

/// <summary>Answers the requests one chat callback refuses, and counts them against the address they came from.</summary>
/// <param name="options">The API options, whose API key throttle settings count the refused requests as well.</param>
/// <param name="scope">What is tried, so that the refusals of one route never throttle another.</param>
/// <param name="timeProvider">The clock of the throttle.</param>
/// <remarks>The throttle only changes the answer of a request that is refused anyway.</remarks>
internal sealed class ChatRefusals(WorkflowApiOptions options, string scope, TimeProvider timeProvider)
{
	private readonly ApiKeyFailureThrottle _throttle = new(options.Authentication.ApiKeyFailureThrottle, timeProvider);

	/// <summary>Refuses a request.</summary>
	/// <param name="context">The request.</param>
	/// <param name="statusCode">The status of the refusal while the address is not throttled.</param>
	/// <returns>The refusal, or <c>429</c> once the address has been refused too often.</returns>
	public ProblemHttpResult Refuse(HttpContext context, int statusCode = StatusCodes.Status401Unauthorized)
	{
		IPAddress? address = context.Connection.RemoteIpAddress;
		ApiKeyThrottleDecision decision = _throttle.TryAcquireScope(address, scope);
		if (!decision.Allowed)
		{
			context.Response.Headers.RetryAfter = Math.Max(1, (long)Math.Ceiling(decision.RetryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
			return TypedResults.Problem(statusCode: StatusCodes.Status429TooManyRequests);
		}

		_throttle.RecordScopeFailure(address, scope);
		return TypedResults.Problem(statusCode: statusCode);
	}
}
