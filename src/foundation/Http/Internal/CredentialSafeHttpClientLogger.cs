// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Http.Logging;

namespace GoldBull.Http.Internal;

/// <summary>
/// Writes one record per request that names only the method, the address, the status and the elapsed time.
/// </summary>
/// <remarks>
/// <para>
/// The record never carries a header, the query string, the user info of the address, a body or the message of an exception:
/// those are where credentials travel, and the structured state of the factory's own loggers keeps them even where the message
/// text masks them. A failure is reported by the type of its exception only.
/// </para>
/// <para>
/// The address is built from components, never from <see cref="UriPartial.Authority"/>, which keeps the user info.
/// </para>
/// </remarks>
/// <param name="logger">The logger the records are written to.</param>
/// <param name="includePath">Whether the path of the address is part of the record.</param>
internal sealed partial class CredentialSafeHttpClientLogger(ILogger logger, bool includePath) : IHttpClientLogger
{
	private const string UNKNOWN_ADDRESS = "(relative)";

	/// <inheritdoc />
	public object? LogRequestStart(HttpRequestMessage request) => null;

	/// <inheritdoc />
	public void LogRequestStop(object? context, HttpRequestMessage request, HttpResponseMessage response, TimeSpan elapsed)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(response);

		RequestCompleted(logger, request.Method.Method, GetAddress(request.RequestUri), (int)response.StatusCode, elapsed.TotalMilliseconds);
	}

	/// <inheritdoc />
	public void LogRequestFailed(object? context, HttpRequestMessage request, HttpResponseMessage? response, Exception exception, TimeSpan elapsed)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(exception);

		// The type only: the message of an exception can quote the address or a value of the request
		RequestFailed(logger, request.Method.Method, GetAddress(request.RequestUri), exception.GetType().FullName ?? exception.GetType().Name, elapsed.TotalMilliseconds);
	}

	private string GetAddress(Uri? uri)
	{
		if (uri is null || !uri.IsAbsoluteUri)
		{
			return UNKNOWN_ADDRESS;
		}

		// Scheme, host and port, plus the path when asked for; the user info, query and fragment are not components of either
		UriComponents components = includePath ? UriComponents.SchemeAndServer | UriComponents.Path : UriComponents.SchemeAndServer;
		return uri.GetComponents(components, UriFormat.UriEscaped);
	}

	[LocalizedLoggerMessage(LogLevel.Information, "HTTP {Method} {Address} returned {StatusCode} after {ElapsedMilliseconds:N1} ms.")]
	private static partial void RequestCompleted(ILogger logger, string method, string address, int statusCode, double elapsedMilliseconds);

	[LocalizedLoggerMessage(LogLevel.Warning, "HTTP {Method} {Address} failed with {ExceptionType} after {ElapsedMilliseconds:N1} ms.")]
	private static partial void RequestFailed(ILogger logger, string method, string address, string exceptionType, double elapsedMilliseconds);
}
