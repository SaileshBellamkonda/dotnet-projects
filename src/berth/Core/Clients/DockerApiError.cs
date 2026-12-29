// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Clients;

/// <summary>
/// Classifies and describes Docker errors.
/// </summary>
internal static class DockerApiError
{
	private const int TOO_MANY_REQUESTS = 429;

	/// <summary>
	/// Gets a value indicating whether the exception represents a transient error that is worth retrying.
	/// </summary>
	/// <remarks>
	/// An <see cref="OperationCanceledException" /> is transient too. A request that times out throws it.
	/// Callers are expected to check their own <see cref="CancellationToken" /> beforehand.
	/// </remarks>
	/// <param name="exception">The exception to classify.</param>
	/// <returns>True if the exception represents a transient error; otherwise, false.</returns>
	public static bool IsTransient(Exception exception)
	{
		if (exception is DockerApiException dockerApiException)
		{
			int statusCode = (int)dockerApiException.StatusCode;
			return statusCode is ((int)HttpStatusCode.RequestTimeout) or TOO_MANY_REQUESTS or (>= 500 and < 600);
		}

		return exception is OperationCanceledException
			or HttpRequestException
			or IOException
			or SocketException
			or TimeoutException;
	}

	/// <summary>
	/// Gets a short description of the exception that is safe to log.
	/// </summary>
	/// <remarks>
	/// The description does not include the engine's message, which may contain sensitive information.
	/// </remarks>
	/// <param name="exception">The exception to describe.</param>
	/// <returns>A short description of the exception.</returns>
	public static string GetReason(Exception exception)
	{
		if (exception is DockerApiException dockerApiException)
		{
			return string.Format(CultureInfo.InvariantCulture, "Docker API status code {0} ({1})", (int)dockerApiException.StatusCode, dockerApiException.StatusCode);
		}

		return exception.GetType().Name;
	}
}
