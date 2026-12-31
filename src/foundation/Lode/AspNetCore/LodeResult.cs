// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.AspNetCore;

/// <summary>
/// A response that negotiates and writes a value in the compact form.
/// </summary>
/// <typeparam name="T">The declared type of the value.</typeparam>
public sealed class LodeResult<T> : IResult, IStatusCodeHttpResult, IContentTypeHttpResult, IValueHttpResult<T>
{
	internal LodeResult(T value, int statusCode)
	{
		Value = value;
		StatusCode = statusCode;
	}

	/// <summary>Gets the value.</summary>
	/// <value>The value.</value>
	public T? Value { get; }

	/// <summary>Gets the status of the response.</summary>
	/// <value>The status.</value>
	public int? StatusCode { get; }

	/// <summary>Gets the media type of the response.</summary>
	/// <value>The media type.</value>
	public string? ContentType => Negotiation.MEDIA_TYPE;

	/// <summary>Writes the response, or problem details with status 406 when the request accepts no Lode type.</summary>
	/// <param name="httpContext">The request.</param>
	/// <returns>A <see cref="Task"/> that completes when the response is written.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="httpContext"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the value cannot be written.</exception>
	public Task ExecuteAsync(HttpContext httpContext)
	{
		ArgumentNullException.ThrowIfNull(httpContext);
		LodeAspNetCoreOptions options = LodeAspNetCoreOptions.For(httpContext);
		if (!Negotiation.Allows(httpContext.Request.Headers.Accept, options.MediaTypes))
		{
			return new ProblemResult(StatusCodes.Status406NotAcceptable, []).ExecuteAsync(httpContext);
		}

		ReadOnlyMemory<byte> body = LodeResponse.Text(Value, typeof(T), options.ContextOf(typeof(T)));
		httpContext.Response.StatusCode = StatusCode ?? StatusCodes.Status200OK;
		return LodeResponse.WriteAsync(httpContext, body, httpContext.RequestAborted);
	}
}
