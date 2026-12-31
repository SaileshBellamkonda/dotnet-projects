// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Connections;

namespace GoldBull.Workflow.Steps.Rest.Internal;

internal sealed partial class RestOperationStep
{
	// Only a GET pages, so every failure of it may be repeated. The pager gives no status and no headers.
	private async Task<string> PageAsync(
		RestCall call, ConnectionDefinition connection, StepRunContext context, RestOperationDefinition operation, RestPagingDefinition paging, RestRequest request)
	{
		CancellationToken cancellationToken = context.CancellationToken;
		int cap = ResponseBytes(connection);
		// The load rules require both limits of a paging entry.
		int maxPages = paging.MaxPages!.Value;
		int maxItems = paging.MaxItems!.Value;
		PagedRequest paged = new()
		{
			Path = request.PathAndQuery,
			Headers = RequestHeaders(request),
			Style = paging.Style,
			ItemsExpression = paging.Items,
			NextExpression = paging.Next,
			ParameterName = paging.Parameter,
			PageSize = paging.PageSize,
			MaxPages = maxPages,
			MaxItems = maxItems,
			MaxTotalBytes = cap,
		};

		try
		{
			PagedResult result;
			try
			{
				result = await services.Pager.ReadAllAsync(connection.Name, context.StepName, paged, cancellationToken).ConfigureAwait(false);
			}
			catch (ConnectionException refused) when (refused.StatusCode is int status && !IsSuccess(status))
			{
				RestErrorMapping? mapped = Mapping(operation, status);
				if (mapped?.Outcome == RestErrorOutcome.Empty)
				{
					if (refused.PagesRead == 0)
					{
						return Finish(call, cap, status, null, 0, truncated: false);
					}

					// A null body would drop the items already read, so a later page fails as if the status had no entry.
					mapped = null;
				}

				throw Failed(call, status, mapped, message: null);
			}

			// Below both limits, only the size can have cut the list.
			if (result.Truncated && result.Pages < maxPages && result.Items.Count < maxItems)
			{
				throw call.Final(RESULT_TOO_LARGE, 200);
			}

			IConnectionRedaction redaction = await services.Redactor.CreateAsync(connection, sentRequest: null, cancellationToken).ConfigureAwait(false);
			JsonArray items = [.. result.Items.Select(item => RestAnswer.Redact(item, redaction))];
			return Finish(call, cap, 200, Select(operation, 200, [], items), result.Pages, result.Truncated);
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			Exception failure = call.AfterSend(exception, status: null, repeatable: true, cancellationToken);
			if (ReferenceEquals(failure, exception))
			{
				throw;
			}

			throw failure;
		}
	}

	// A header of a body means nothing on a GET, and the pager refuses one.
	private static Dictionary<string, string> RequestHeaders(RestRequest request)
	{
		using HttpRequestMessage probe = new();
		return request.Headers
			.Where(header => probe.Headers.TryAddWithoutValidation(header.Key, header.Value))
			.ToDictionary(header => header.Key, header => header.Value, StringComparer.OrdinalIgnoreCase);
	}
}
