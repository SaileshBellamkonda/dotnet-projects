// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

using GoldBull.Connections;

using static GoldBull.Workflow.Steps.Rest.Internal.RestDefinitionRules;

namespace GoldBull.Workflow.Steps.Rest.Internal;

/// <summary>Checks one operation: its request, expressions, status mappings and paging.</summary>
internal static partial class RestOperationRules
{
	private const int MAX_PAGES = 1000;
	private const int MAX_PAGE_SIZE = 1000;
	private const int MAX_ITEMS = 100_000;
	private const int MAX_MAPPINGS = 100;

	internal static void Check(string name, RestOperationDefinition operation)
	{
		Require(operation.Method is "GET" or "HEAD" or "POST" or "PUT" or "PATCH" or "DELETE" or "OPTIONS",
			name, "method", "the method is GET, HEAD, POST, PUT, PATCH, DELETE or OPTIONS.");

		if (operation.Input is { } input)
		{
			RestSchemaRules.CheckInput(name, input);
		}

		RestRequestRules.Check(name, operation);
		CheckExpression(operation.Body, name, "body");
		CheckExpression(operation.Output?.Select, name, "output.select");
		if (operation.Output?.Schema is { } schema)
		{
			RestSchemaRules.Check(name, "output.schema", schema);
		}

		CheckErrors(name, operation);
		if (operation.Paging is { } paging)
		{
			CheckPaging(name, operation.Method, paging);
		}
	}

	private static void CheckExpression(string? expression, string operation, string member)
		=> Require(expression is null || RestExpressions.IsValid(expression), operation, member, "it is not a JMESPath expression.");

	private static void CheckErrors(string name, RestOperationDefinition operation)
	{
		if (operation.Errors is not { } errors)
		{
			return;
		}

		Require(errors.Count <= MAX_MAPPINGS, name, "errors", "there are more than 100 mappings.");

		// A call without a side effect, or one the service can recognise when it comes again, may be sent again.
		bool repeatable = operation.Method is "GET" or "HEAD" or "OPTIONS" || operation.Idempotent || operation.IdempotencyHeader is not null;
		List<(int From, int To)> ranges = [];
		foreach ((string status, RestErrorMapping mapping) in errors)
		{
			string member = $"errors.{status}";
			Match match = StatusRange().Match(status);
			Require(match.Success, name, member, "it is neither a status from 100 to 599 nor a range of them.");
			int from = int.Parse(match.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);
			int to = match.Groups[2].Success ? int.Parse(match.Groups[2].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture) : from;
			Require(from <= to, name, member, "the range ends before it starts.");

			// The narrower of two entries wins, so two entries have to be apart or one inside the other.
			Require(ranges.TrueForAll(other => to < other.From || from > other.To
				|| ((from, to) != other && ((from >= other.From && to <= other.To) || (other.From >= from && other.To <= to)))),
				name, member, "it overlaps another entry without being inside it or around it.");
			ranges.Add((from, to));

			Require(mapping is not null && Enum.IsDefined(mapping.Outcome), name, member, "it needs an outcome: fail, retry or empty.");
			// Require above throws for a null entry.
			Require(mapping!.Outcome != RestErrorOutcome.Retry || repeatable,
				name, member, "retry needs 'idempotent' or 'idempotencyHeader' on a method that writes.");
			CheckExpression(mapping.Message, name, $"{member}.message");
		}
	}

	private static void CheckPaging(string name, string method, RestPagingDefinition paging)
	{
		Require(method == "GET", name, "paging", "only a GET operation can page.");
		Require(Enum.IsDefined(paging.Style), name, "paging.style", "the style is not known.");
		Require(paging.MaxPages is >= 1 and <= MAX_PAGES, name, "paging.maxPages", "it is required and is from 1 to 1000.");
		Require(paging.MaxItems is >= 1 and <= MAX_ITEMS, name, "paging.maxItems", "it is required and is from 1 to 100000.");
		Require(paging.PageSize is null or (>= 1 and <= MAX_PAGE_SIZE), name, "paging.pageSize", "it is from 1 to 1000.");
		Require(paging.Style is not (PagingStyle.Offset or PagingStyle.PageNumber or PagingStyle.Cursor) || !string.IsNullOrEmpty(paging.Parameter),
			name, "paging.parameter", "this style needs the name of a query parameter.");
		Require(paging.Style is not (PagingStyle.Cursor or PagingStyle.NextLink) || !string.IsNullOrEmpty(paging.Next),
			name, "paging.next", "this style needs an expression for the next page.");
		CheckExpression(paging.Items, name, "paging.items");
		CheckExpression(paging.Next, name, "paging.next");
	}

	[GeneratedRegex(@"^([1-5][0-9]{2})(?:-([1-5][0-9]{2}))?\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
	private static partial Regex StatusRange();
}
