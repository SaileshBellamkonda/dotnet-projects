// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

using GoldBull.Workflow.Steps.Rest.Internal;

using Microsoft.OpenApi;

namespace GoldBull.Workflow.Steps.Rest.OpenApi.Internal;

/// <summary>An operation the caller asked for.</summary>
internal sealed record OpenApiSelected(string Path, string Method, IOpenApiPathItem Item, OpenApiOperation Operation);

/// <summary>Chooses the operations of a document and names them.</summary>
internal static partial class OpenApiSelection
{
	private const int MAX_NAME = 128;
	private const int ROOM_FOR_A_NUMBER = 6;

	private static readonly string[] _methods = ["GET", "HEAD", "POST", "PUT", "PATCH", "DELETE", "OPTIONS"];

	public static List<OpenApiSelected> Select(
		OpenApiDocument source, IReadOnlyList<string> patterns, OpenApiReport report, int mostUnfiltered, int most)
	{
		List<OpenApiSelected> selected = [];
		foreach ((string path, IOpenApiPathItem item) in source.Paths ?? [])
		{
			if (item.Operations is not { } operations)
			{
				if (item is OpenApiPathItemReference { Target: null })
				{
					report.Warn($"the path '{report.Name(path)}' is left out: its reference cannot be followed.");
				}

				continue;
			}

			foreach ((HttpMethod method, OpenApiOperation operation) in operations)
			{
				// Paths can share one item, so its names are counted for every path.
				report.Charge(path);
				report.Charge(operation.OperationId ?? string.Empty);
				if (patterns.Count > 0 && !patterns.Any(pattern => Matches(pattern, pattern.StartsWith('/') ? path : operation.OperationId)))
				{
					continue;
				}

				if (!_methods.Contains(method.Method, StringComparer.OrdinalIgnoreCase))
				{
					report.Warn($"'{report.Name(operation.OperationId ?? path)}' is left out: the step does not send {report.Name(method.Method)}.");
				}
				else if (RestSecretRules.HoldsSecret(path))
				{
					report.Warn($"'{report.Name(operation.OperationId)}' is left out: its path holds what looks like a secret.");
				}
				else
				{
					selected.Add(new OpenApiSelected(path, method.Method.ToUpperInvariant(), item, operation));
				}
			}
		}

		if (patterns.Count == 0 && selected.Count > mostUnfiltered)
		{
			throw new OpenApiRefusedException($"the document has more than {mostUnfiltered} operations: select some with a pattern.");
		}

		return selected.Count > most
			? throw new OpenApiRefusedException($"the patterns select more than {most} operations.")
			: selected;
	}

	/// <summary>Names an operation after its <c>operationId</c>, or else its method and path.</summary>
	public static string UniqueName(OpenApiSelected selected, Func<string, bool> taken)
	{
		string name = Valid(selected.Operation.OperationId);
		if (name.Length == 0 || RestSecretRules.HoldsSecret(name))
		{
			name = Valid($"{Lower(selected.Method)} {selected.Path}");
		}

		if (!taken(name))
		{
			return name;
		}

		string stem = name.Length <= MAX_NAME - ROOM_FOR_A_NUMBER ? name : name[..(MAX_NAME - ROOM_FOR_A_NUMBER)];
		int number = 2;
		while (taken(string.Create(CultureInfo.InvariantCulture, $"{stem}-{number}")))
		{
			number++;
		}

		return string.Create(CultureInfo.InvariantCulture, $"{stem}-{number}");
	}

	private static string Lower(string method) => method switch
	{
		"GET" => "get",
		"HEAD" => "head",
		"POST" => "post",
		"PUT" => "put",
		"PATCH" => "patch",
		"DELETE" => "delete",
		_ => "options",
	};

	private static string Valid(string? text)
	{
		string name = Invalid().Replace(text ?? string.Empty, "-").Trim('-');
		return name.Length <= MAX_NAME ? name : name[..MAX_NAME];
	}

	// '*' stands for any characters. Going back to the last one keeps the time linear in the two lengths together.
	private static bool Matches(string pattern, string? text)
	{
		if (text is null)
		{
			return false;
		}

		int at = 0;
		int from = 0;
		int star = -1;
		int resume = 0;
		while (from < text.Length)
		{
			if (at < pattern.Length && pattern[at] == '*')
			{
				star = at++;
				resume = from;
			}
			else if (at < pattern.Length && pattern[at] == text[from])
			{
				at++;
				from++;
			}
			else if (star >= 0)
			{
				at = star + 1;
				from = ++resume;
			}
			else
			{
				return false;
			}
		}

		return pattern.AsSpan(at).TrimStart('*').IsEmpty;
	}

	[GeneratedRegex("[^A-Za-z0-9_-]+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
	private static partial Regex Invalid();
}
