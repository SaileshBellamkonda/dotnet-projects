// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.NetTiller;

/// <summary>
/// Turns NetTiller exceptions into RFC 9457 problem responses, in one endpoint filter shared by every device endpoint.
/// </summary>
/// <remarks>
/// NetTiller's exception messages are written never to contain device output or secrets, so the message is safe to return.
/// A caller that disconnects cancels the operation through <c>HttpContext.RequestAborted</c>; that is answered with 499 and
/// is not an error.
/// </remarks>
internal static class NetTillerProblems
{
	/// <summary>The endpoint filter.</summary>
	/// <param name="context">The invocation context.</param>
	/// <param name="next">The rest of the pipeline.</param>
	/// <returns>The handler's result, or a problem result.</returns>
	public static async ValueTask<object?> HandleAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(next);

		try
		{
			return await next(context).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (context.HttpContext.RequestAborted.IsCancellationRequested)
		{
			return Results.StatusCode(StatusCodes.Status499ClientClosedRequest);
		}
		catch (NetTillerException exception)
		{
			return ToResult(exception);
		}
	}

	private static IResult ToResult(NetTillerException exception)
	{
		(int status, string title) = exception switch
		{
			DeviceHostKeyException => (StatusCodes.Status502BadGateway, "The device presented an unexpected SSH host key"),
			DeviceAuthenticationException => (StatusCodes.Status502BadGateway, "The device rejected the credentials"),
			DeviceConnectTimeoutException => (StatusCodes.Status504GatewayTimeout, "Connecting to the device timed out"),
			DeviceConnectionException => (StatusCodes.Status502BadGateway, "The device could not be reached"),
			DeviceBusyException => (StatusCodes.Status503ServiceUnavailable, "The device has no free session slot"),
			DeviceUnsupportedException => (StatusCodes.Status501NotImplemented, "The device type does not support this operation"),
			DeviceConfigException => (StatusCodes.Status422UnprocessableEntity, "The device rejected the configuration"),
			DeviceModeException => (StatusCodes.Status409Conflict, "The device could not enter the required mode"),
			DeviceReadTimeoutException => (StatusCodes.Status504GatewayTimeout, "The device did not answer in time"),
			_ => (StatusCodes.Status502BadGateway, "The device operation failed"),
		};

		Dictionary<string, object?> extensions = new() { ["errorKind"] = exception.GetType().Name };

		if (exception is DeviceHostKeyException { PresentedFingerprintSha256: { } fingerprint })
		{
			extensions["presentedFingerprintSha256"] = fingerprint;
		}

		return Results.Problem(title: title, detail: exception.Message, statusCode: status, extensions: extensions);
	}
}
