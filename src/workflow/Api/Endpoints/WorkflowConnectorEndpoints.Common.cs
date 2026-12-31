// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Workflow.Store;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace GoldBull.Workflow.Api.Endpoints;

internal static partial class WorkflowConnectorEndpoints
{
	private const string NOT_FOUND = "The task hub has no such connector version.";

	private const string NAMES_REFUSED = "The caller may not use every step name of this connector.";

	// Throws on anything that is not UTF-8, so that the text stored is the bytes received.
	private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	/// <summary>Answers a refusal, and gives the log its reason when the route is logged.</summary>
	private static ProblemHttpResult Refuse(HttpContext context, int statusCode, string reason, IReadOnlyList<string>? problems = null)
	{
		if (context.GetEndpoint()?.Metadata.GetMetadata<ConnectorAuditMetadata>() is not null)
		{
			ConnectorAudit.Of(context).Reason = reason;
		}

		return TypedResults.Problem(
			reason,
			statusCode: statusCode,
			extensions: problems is null ? null : new Dictionary<string, object?>(StringComparer.Ordinal) { ["problems"] = problems });
	}

	private static ProblemHttpResult HubMissing(HttpContext context)
		=> Refuse(context, StatusCodes.Status404NotFound, "There is no such task hub.");

	private static ProblemHttpResult FacetMissing(HttpContext context)
		=> Refuse(context, StatusCodes.Status501NotImplemented, "The configured store for this task hub does not implement the connector facet.");

	private static ProblemHttpResult ValidatorMissing(HttpContext context)
		=> Refuse(context, StatusCodes.Status501NotImplemented, "The host registers no connector validator.");

	private static ProblemHttpResult TooLarge(HttpContext context, int most)
		=> Refuse(context, StatusCodes.Status413PayloadTooLarge, $"The request body takes at most {most} bytes.");

	private static IWorkflowStore? Store(HttpContext context, string taskHub)
		=> context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub);

	/// <summary>Reads the body, or <see langword="null"/> when it is longer than <paramref name="most"/> bytes.</summary>
	private static async Task<byte[]?> ReadBodyAsync(HttpContext context, int most, CancellationToken cancellationToken)
	{
		// A declared length is refused without reading; a chunked body is counted while it arrives.
		if (context.Request.ContentLength > most)
		{
			return null;
		}

		MemoryStream body = new();
		await using ConfiguredAsyncDisposable bodyRelease = body.ConfigureAwait(false);
		byte[] buffer = new byte[16 * 1024];
		int read;
		while ((read = await context.Request.Body.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
		{
			if (body.Length + read > most)
			{
				return null;
			}

			await body.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
		}

		return body.ToArray();
	}

	/// <summary>Decodes a body as UTF-8, or <see langword="null"/> when it is something else.</summary>
	private static string? Decode(byte[] body)
	{
		try
		{
			return _strictUtf8.GetString(body);
		}
		catch (DecoderFallbackException)
		{
			return null;
		}
	}
}
