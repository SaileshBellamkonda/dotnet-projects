// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using GoldBull.Workflow.Steps.Rest.Internal;

using Microsoft.OpenApi;

namespace GoldBull.Workflow.Steps.Rest.OpenApi.Internal;

/// <summary>Makes a definition operation from an operation of a document, or says why it cannot.</summary>
internal sealed partial class OpenApiOperationMapper(OpenApiReport report, OpenApiSchemaMapper schemas, ISet<string> keyHeaders, ISet<string> keyParameters)
{
	// Below the 64 KiB a worker registers, with room for what the step puts around a schema.
	private const int MAX_SCHEMA_BYTES = 63 * 1024;
	private const int MAX_ARGUMENT = 128;

	// An argument is a property of the input schema, two JSON values down.
	private static readonly OpenApiDepth _argument = new(2, 3);

	// Query parameters that carry the key of a connection even where no security scheme says so.
	private static readonly string[] _keyNames = ["api_key", "apikey", "access_token"];

	/// <summary>Maps one operation.</summary>
	/// <returns>The operation, or <see langword="null"/> after a warning that says why it is left out.</returns>
	public RestOperationDefinition? Map(string name, string method, string path, IOpenApiPathItem item, OpenApiOperation operation)
	{
		if (operation.Callbacks is { Count: > 0 })
		{
			report.Warn($"the callbacks of '{name}' are left out.");
		}

		Arguments arguments = new();
		foreach (IOpenApiParameter parameter in Parameters(item, operation))
		{
			if (!Add(name, parameter, arguments))
			{
				return null;
			}
		}

		if (!AddBody(name, operation.RequestBody, arguments))
		{
			return null;
		}

		JsonElement? input = InputSchema(name, arguments);
		if (arguments.Properties.Count > 0 && input is null)
		{
			return null;
		}

		return new RestOperationDefinition
		{
			Label = report.Text(operation.Summary, 100),
			Description = report.Text(operation.Description, 1000),
			Method = method,
			Path = path,
			Query = arguments.Query.Count > 0 ? arguments.Query : null,
			Headers = arguments.Headers.Count > 0 ? arguments.Headers : null,
			Body = arguments.Body,
			Input = input,
			Output = Output(name, operation),
		};
	}

	private List<IOpenApiParameter> Parameters(IOpenApiPathItem item, OpenApiOperation operation)
	{
		// An operation replaces a parameter of its path by name and place.
		Dictionary<(string?, ParameterLocation?, int), IOpenApiParameter> found = [];
		int unnamed = 0;
		foreach (IOpenApiParameter parameter in (item.Parameters ?? []).Concat(operation.Parameters ?? []))
		{
			// Paths can share one list, so it is counted for every operation.
			report.Charge(parameter.Name ?? string.Empty);
			found[(parameter.Name, parameter.In, parameter.Name is null ? ++unnamed : 0)] = parameter;
		}

		return [.. found.Values];
	}

	// False when the operation cannot do without the parameter.
	private bool Add(string operation, IOpenApiParameter parameter, Arguments arguments)
	{
		if (parameter.Name is not { Length: > 0 } name || parameter.In is not { } place)
		{
			report.Warn($"a parameter of '{operation}' cannot be read, for example through a reference that is not followed.");
			return true;
		}

		string shown = report.Name(name);
		if (place == ParameterLocation.Header && IsRefusedHeader(name))
		{
			report.Warn($"the header '{shown}' of '{operation}' is left out: a definition cannot set it, the connection does.");
			return true;
		}

		if (place == ParameterLocation.Query && (keyParameters.Contains(name) || _keyNames.Contains(name, StringComparer.OrdinalIgnoreCase)))
		{
			report.Warn($"the query parameter '{shown}' of '{operation}' is left out: it holds the key of the connection.");
			return true;
		}

		bool required = parameter.Required || place == ParameterLocation.Path;
		if (place == ParameterLocation.Cookie)
		{
			return Refuse(operation, $"the cookie parameter '{shown}'", required);
		}

		if (name.Length > MAX_ARGUMENT || !ArgumentName().IsMatch(name) || arguments.Properties.ContainsKey(name))
		{
			return Refuse(operation, $"the parameter '{shown}', whose name cannot be an argument,", required);
		}

		if (parameter.Schema is null && parameter.Content is { Count: > 0 })
		{
			return Refuse(operation, $"the parameter '{shown}', which is described by a content type,", required);
		}

		JsonObject schema = schemas.Map(parameter.Schema, _argument, input: true);
		if (HoldsSeveral(schema))
		{
			return Refuse(operation, $"the parameter '{shown}', a list or an object,", required);
		}

		if (schema["description"] is null && report.Text(parameter.Description, 1000) is { } description)
		{
			schema["description"] = description;
		}

		arguments.Properties[name] = schema;
		if (required)
		{
			arguments.Required.Add(name);
		}

		string placeholder = $"{{{name}}}";
		if (place == ParameterLocation.Query)
		{
			arguments.Query[name] = placeholder;
		}
		else if (place == ParameterLocation.Header)
		{
			arguments.Headers[name] = placeholder;
		}

		return true;
	}

	private bool IsRefusedHeader(string name)
		=> !HeaderName().IsMatch(name)
			|| RestSecretRules.IsReservedHeader(name) || RestSecretRules.IsCredentialName(name) || keyHeaders.Contains(name)
			|| name.Equals("Accept", StringComparison.OrdinalIgnoreCase) || name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase);

	private bool Refuse(string operation, string what, bool required)
	{
		report.Warn(required
			? $"'{operation}' is left out: it needs {what} which cannot be expressed."
			: $"{what} of '{operation}' cannot be expressed and is not sent.");
		return !required;
	}

	private static bool HoldsSeveral(JsonObject schema)
		=> schema["items"] is not null || schema["properties"] is not null
			|| (schema["type"]?.ToJsonString() is { } type && (type.Contains("array", StringComparison.Ordinal) || type.Contains("object", StringComparison.Ordinal)));

	// The body is one argument, so that its names cannot meet those of the parameters and its schema stays whole.
	private bool AddBody(string operation, IOpenApiRequestBody? body, Arguments arguments)
	{
		if (body?.Content is not { Count: > 0 } content)
		{
			if (body is OpenApiRequestBodyReference { Target: null })
			{
				report.Warn($"the request body of '{operation}' cannot be read through its reference and is not sent.");
			}

			return true;
		}

		if (Json(content) is not { } media)
		{
			string types = string.Join(", ", content.Keys.Take(5).Select(report.Name));
			return Refuse(operation, $"a request body of {types}", body.Required);
		}

		string name = "body";
		while (arguments.Properties.ContainsKey(name))
		{
			name = name == "body" ? "requestBody" : name + "_";
		}

		arguments.Properties[name] = schemas.Map(media.Schema, _argument, input: true);
		if (body.Required)
		{
			arguments.Required.Add(name);
		}

		arguments.Body = name;
		return true;
	}

	private OpenApiMediaType? Json(IDictionary<string, OpenApiMediaType> content)
		=> content.FirstOrDefault(entry =>
		{
			report.Charge(entry.Key);
			string type = entry.Key.Split(';')[0].Trim();
			return type.Equals("application/json", StringComparison.OrdinalIgnoreCase) || type.EndsWith("+json", StringComparison.OrdinalIgnoreCase);
		}).Value;

	private JsonElement? InputSchema(string operation, Arguments arguments)
	{
		if (arguments.Properties.Count == 0)
		{
			return null;
		}

		JsonObject schema = new() { ["type"] = "object", ["properties"] = arguments.Properties };
		if (arguments.Required.Count > 0)
		{
			schema["required"] = new JsonArray([.. arguments.Required.Select(name => (JsonNode)name)]);
		}

		if (Element(schema) is { } whole)
		{
			return whole;
		}

		if (arguments.Body is { } body)
		{
			arguments.Properties[body] = new JsonObject();
			report.Warn($"the schema of the request body of '{operation}' is larger than 64 KiB and is not checked.");
			if (Element(schema) is { } without)
			{
				return without;
			}
		}

		report.Warn($"'{operation}' is left out: the schema of its arguments is larger than 64 KiB.");
		return null;
	}

	private static JsonElement? Element(JsonObject schema)
	{
		string text = schema.ToJsonString();
		return Encoding.UTF8.GetByteCount(text) <= MAX_SCHEMA_BYTES ? JsonElement.Parse(text) : null;
	}

	private RestOutputDefinition? Output(string operation, OpenApiOperation source)
	{
		OpenApiResponses responses = source.Responses ?? [];
		foreach (string status in responses.Keys)
		{
			report.Charge(status);
		}

		foreach ((string status, IOpenApiResponse response) in responses.OrderBy(entry => entry.Key, StringComparer.Ordinal))
		{
			if (status.StartsWith('2') && response.Content is { } content && Json(content) is { Schema: { } schema })
			{
				if (Element(schemas.Map(schema, new OpenApiDepth(1, 1), input: false)) is { } written)
				{
					return new RestOutputDefinition { Schema = written };
				}

				report.Warn($"the response schema of '{operation}' is larger than 64 KiB and is left out.");
				return null;
			}
		}

		return null;
	}

	[GeneratedRegex("""^[^{}"':,\s/]+\z""", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
	private static partial Regex ArgumentName();

	[GeneratedRegex(@"^[A-Za-z0-9!#$%&'*+.^_`|~-]{1,128}\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
	private static partial Regex HeaderName();

	// What the parameters and the body of one operation become.
	private sealed class Arguments
	{
		public JsonObject Properties { get; } = [];

		public List<string> Required { get; } = [];

		public Dictionary<string, string> Query { get; } = new(StringComparer.Ordinal);

		public Dictionary<string, string> Headers { get; } = new(StringComparer.OrdinalIgnoreCase);

		public string? Body { get; set; }
	}
}
