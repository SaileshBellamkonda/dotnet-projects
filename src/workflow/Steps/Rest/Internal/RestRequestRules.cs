// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text.Json;
using System.Text.RegularExpressions;

using GoldBull.Connections;

using static GoldBull.Workflow.Steps.Rest.Internal.RestDefinitionRules;

namespace GoldBull.Workflow.Steps.Rest.Internal;

/// <summary>Checks what an operation puts into a request: the path, the query, the headers and the literals in them.</summary>
internal static partial class RestRequestRules
{
	private const int MAX_PATH = 2048;
	private const int MAX_PARAMETERS = 100;
	private const string SECRET = "it holds what looks like a secret; a credential belongs to the connection.";

	private static readonly Uri _probe = new("https://definition.invalid/");

	private static readonly SearchValues<char> _tokenCharacters =
		SearchValues.Create("!#$%&'*+-.^_`|~0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");

	internal static void Check(string name, RestOperationDefinition operation)
	{
		HashSet<string> arguments = new(StringComparer.Ordinal);
		HashSet<string> required = new(StringComparer.Ordinal);
		ReadArguments(operation.Input, arguments, required);

		CheckPath(name, operation.Path, required);
		if (operation.Body is { } body)
		{
			Require(!RestSecretRules.HoldsSecret(body), name, "body", SECRET);
		}

		CheckParameters(name, "query", operation.Query, arguments, headers: null);
		CheckParameters(name, "headers", operation.Headers, arguments, headers: operation);
		if (operation.IdempotencyHeader is { } header)
		{
			Require(IsToken(header), name, "idempotencyHeader", "it is not a header name.");
			Require(!RestSecretRules.IsReservedHeader(header), name, "idempotencyHeader", "a definition cannot set this header.");
		}
	}

	private static void ReadArguments(JsonElement? input, HashSet<string> arguments, HashSet<string> required)
	{
		if (input is not { } schema)
		{
			return;
		}

		if (schema.TryGetProperty("properties", out JsonElement properties))
		{
			arguments.UnionWith(properties.EnumerateObject().Select(property => property.Name));
		}

		if (schema.TryGetProperty("required", out JsonElement names))
		{
			required.UnionWith(names.EnumerateArray().Select(item => item.GetString()!));
			required.IntersectWith(arguments);
		}
	}

	private static void CheckPath(string name, string path, HashSet<string> required)
	{
		Require(path is { Length: > 0 and <= MAX_PATH }, name, "path", "a path has 1 to 2048 characters.");
		Require(!RestSecretRules.HoldsSecret(path), name, "path", SECRET);
		Require(path[0] is not ('/' or '\\') && path.AsSpan().IndexOfAny('?', '#') < 0, name, "path", "a path is relative, without a query or a fragment.");

		string literal = Placeholder().Replace(path, match =>
		{
			Require(required.Contains(match.Groups[1].Value), name, "path", "a placeholder of the path names a required property of 'input'.");
			return "x";
		});
		Require(literal.AsSpan().IndexOfAny('{', '}') < 0, name, "path", "a brace stands outside a placeholder.");

		// The rule of the request URI: no scheme, authority, backslash, control character or dot segment, percent encoded or not.
		try
		{
			_ = ConnectionRequestUri.Create("definition", _probe, literal);
		}
		catch (ConnectionException)
		{
			Require(false, name, "path", "a path stays below the base address and holds no dot segment.");
		}
	}

	// A header is checked further than a query parameter: headers is the operation when the values are headers.
	private static void CheckParameters(
		string name, string member, IReadOnlyDictionary<string, string>? parameters, HashSet<string> arguments, RestOperationDefinition? headers)
	{
		if (parameters is null)
		{
			return;
		}

		Require(parameters.Count <= MAX_PARAMETERS, name, member, "there are more than 100 entries.");
		HashSet<string> seen = new(headers is null ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
		foreach ((string key, string value) in parameters)
		{
			Require(headers is null ? key.Length > 0 && !key.Any(char.IsControl) && key.AsSpan().IndexOfAny('{', '}') < 0 : IsToken(key),
				name, member, "a name of an entry is not valid.");
			string entry = $"{member}.{key}";
			Require(seen.Add(key), name, entry, "it is set twice.");
			if (headers is not null)
			{
				Require(!RestSecretRules.IsReservedHeader(key), name, entry, "a definition cannot set this header.");
				Require(!RestSecretRules.IsCredentialName(key) || string.Equals(key, headers.IdempotencyHeader, StringComparison.OrdinalIgnoreCase),
					name, entry, "a header for a credential belongs to the connection.");
			}

			Require(value is not null, name, entry, "the value is a text.");
			Require(headers is null || !value!.Any(character => char.IsControl(character) && character != '\t'), name, entry, "a header value holds no control character.");

			Match placeholder = Placeholder().Match(value!);
			if (placeholder.Success && placeholder.Length == value!.Length)
			{
				Require(arguments.Contains(placeholder.Groups[1].Value), name, entry, "a placeholder names a property of 'input'.");
				continue;
			}

			Require(!placeholder.Success, name, entry, "a placeholder is the whole value.");
			Require(!RestSecretRules.HoldsSecret(value!), name, entry, SECRET);
			Require(headers is not null || !RestSecretRules.IsCredentialName(key), name, entry, SECRET);
		}
	}

	private static bool IsToken(string header) => header.Length > 0 && !header.AsSpan().ContainsAnyExcept(_tokenCharacters);

	// JSON text such as {"a":1} is not a placeholder, so the quote, colon, comma and space are not part of a name.
	[GeneratedRegex("""\{([^{}"':,\s/]+)\}""", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
	private static partial Regex Placeholder();
}
