// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;

namespace GoldBull.Lode.AspNetCore;

/// <summary>
/// Writes problem details.
/// </summary>
/// <remarks>
/// The diagnostics of a fault of the server are written to the log and not to the client.
/// </remarks>
/// <param name="status">The status.</param>
/// <param name="diagnostics">The diagnostics.</param>
internal sealed partial class ProblemResult(int status, IReadOnlyList<LodeDiagnostic> diagnostics) : IResult
{
	/// <inheritdoc/>
	[SuppressMessage("Usage", "RCS1261:Resource can be disposed asynchronously", Justification = "The writer is over a buffer in memory, so disposing it has nothing to wait for.")]
	public async Task ExecuteAsync(HttpContext httpContext)
	{
		ArgumentNullException.ThrowIfNull(httpContext);
		bool excerpts = httpContext.RequestServices.GetService<LodeAspNetCoreOptions>() is not null
			&& LodeAspNetCoreOptions.For(httpContext).IncludeDiagnosticExcerpts;
		if (status >= StatusCodes.Status500InternalServerError && httpContext.RequestServices.GetService<ILoggerFactory>() is { } factory)
		{
			ILogger logger = factory.CreateLogger("GoldBull.Lode.AspNetCore");
			foreach (LodeDiagnostic diagnostic in diagnostics)
			{
				LogFault(logger, diagnostic.Code, diagnostic.Message, diagnostic.Source, diagnostic.Line, diagnostic.Column);
			}
		}

		ArrayBufferWriter<byte> body = new();
		using (Utf8JsonWriter json = new(body))
		{
			Write(json, excerpts);
		}

		httpContext.Response.StatusCode = status;
		httpContext.Response.ContentType = "application/problem+json";
		httpContext.Response.ContentLength = body.WrittenCount;
		await httpContext.Response.Body.WriteAsync(body.WrittenMemory, httpContext.RequestAborted).ConfigureAwait(false);
	}

	[LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "{Code}: {Message} ({Source}:{Line}:{Column})")]
	private static partial void LogFault(ILogger logger, string code, string message, string? source, int line, int column);

	private void Write(Utf8JsonWriter json, bool excerpts)
	{
		json.WriteStartObject();
		json.WriteString("type", "about:blank");
		json.WriteString("title", ReasonPhrases.GetReasonPhrase(status));
		json.WriteNumber("status", status);
		if (status < StatusCodes.Status500InternalServerError && diagnostics.Count > 0)
		{
			json.WriteStartArray("diagnostics");
			foreach (LodeDiagnostic diagnostic in diagnostics)
			{
				json.WriteStartObject();
				json.WriteString("code", diagnostic.Code);
				json.WriteString("severity", diagnostic.Severity switch
				{
					LodeDiagnosticSeverity.Info => "Info",
					LodeDiagnosticSeverity.Warning => "Warning",
					_ => "Error",
				});
				json.WriteString("message", diagnostic.Message);
				// A diagnostic of the input as a whole, such as one of its size, has no position.
				if (diagnostic.Line > 0)
				{
					json.WriteNumber("line", diagnostic.Line);
					json.WriteNumber("column", diagnostic.Column);
					json.WriteNumber("byteOffset", diagnostic.ByteOffset);
				}
				if (diagnostic.Path is { } path)
				{
					json.WriteString("path", path);
				}

				if (excerpts && diagnostic.Excerpt.Length > 0)
				{
					json.WriteString("excerpt", diagnostic.Excerpt);
				}

				json.WriteEndObject();
			}

			json.WriteEndArray();
		}

		json.WriteEndObject();
	}
}
