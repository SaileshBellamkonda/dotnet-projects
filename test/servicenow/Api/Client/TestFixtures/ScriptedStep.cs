// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Api.Client.TestFixtures;

/// <summary>
/// One scripted outcome of <see cref="ScriptedHttpMessageHandler"/>: either an HTTP response or a transport failure.
/// </summary>
/// <param name="Status">The status code to answer with, or <see langword="null"/> to throw an <see cref="HttpRequestException"/>.</param>
/// <param name="Body">The response body, JSON unless <paramref name="ContentType"/> says otherwise.</param>
/// <param name="RetryAfter">The raw <c>Retry-After</c> header value, or <see langword="null"/> to send none.</param>
/// <param name="ContentType">The media type of the body, or <see langword="null"/> for <c>application/json</c>.</param>
/// <param name="TotalCount">The raw <c>X-Total-Count</c> header value, or <see langword="null"/> to send none.</param>
internal sealed record ScriptedStep(HttpStatusCode? Status, string Body, string? RetryAfter, string? ContentType = null, string? TotalCount = null)
{
	/// <summary>
	/// A 200 response carrying a ServiceNow Table API body.
	/// </summary>
	public static ScriptedStep Ok { get; } = new(HttpStatusCode.OK, """{"result":{"sys_id":"abc"}}""", null);

	/// <summary>
	/// A 200 response carrying a ServiceNow Import Set body.
	/// </summary>
	public static ScriptedStep OkImport { get; } = new(HttpStatusCode.OK, """{"import_set":"IS1","staging_table":"u_import","result":[]}""", null);

	/// <summary>
	/// A transport failure: the handler throws an <see cref="HttpRequestException"/> instead of answering.
	/// </summary>
	public static ScriptedStep TransportFailure { get; } = new(null, string.Empty, null);

	/// <summary>
	/// Creates an error response with the given status and optional <c>Retry-After</c> header.
	/// </summary>
	/// <param name="status">The status code to answer with.</param>
	/// <param name="retryAfter">The raw <c>Retry-After</c> header value, or <see langword="null"/> to send none.</param>
	/// <returns>The scripted step.</returns>
	public static ScriptedStep Error(HttpStatusCode status, string? retryAfter = null) => new(status, """{"error":{"message":"scripted"}}""", retryAfter);

	/// <summary>
	/// Creates a 200 response with a JSON body and no other header.
	/// </summary>
	/// <param name="body">The JSON response body.</param>
	/// <param name="totalCount">The raw <c>X-Total-Count</c> header value, or <see langword="null"/> to send none.</param>
	/// <returns>The scripted step.</returns>
	public static ScriptedStep Json(string body, string? totalCount = null) => new(HttpStatusCode.OK, body, null, null, totalCount);

	/// <summary>
	/// Creates a response of any status with a body of any media type.
	/// </summary>
	/// <param name="status">The status code to answer with.</param>
	/// <param name="body">The response body.</param>
	/// <param name="contentType">The media type of the body.</param>
	/// <returns>The scripted step.</returns>
	public static ScriptedStep Of(HttpStatusCode status, string body, string contentType) => new(status, body, null, contentType);

	/// <summary>
	/// Materializes the step for one request.
	/// </summary>
	/// <param name="request">The request being answered; real handlers always attach it to the response, and Refit requires it.</param>
	/// <returns>The scripted response.</returns>
	/// <exception cref="HttpRequestException">Thrown when the step is a transport failure.</exception>
	public HttpResponseMessage CreateResponse(HttpRequestMessage request)
	{
		if (Status is null)
		{
			throw new HttpRequestException("Scripted transport failure.");
		}

		HttpResponseMessage response = new(Status.Value)
		{
			RequestMessage = request,
			Content = new StringContent(Body, Encoding.UTF8, ContentType ?? "application/json"),
		};
		if (RetryAfter is not null)
		{
			response.Headers.TryAddWithoutValidation("Retry-After", RetryAfter);
		}

		if (TotalCount is not null)
		{
			response.Headers.TryAddWithoutValidation("X-Total-Count", TotalCount);
		}

		return response;
	}
}
