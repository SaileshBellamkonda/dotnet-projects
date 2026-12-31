// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.Workflow.Steps.Rest.Internal;
using GoldBull.Workflow.Steps.Rest.OpenApi.Internal;

using Microsoft.OpenApi;
using Microsoft.OpenApi.Reader;

namespace GoldBull.Workflow.Steps.Rest.OpenApi;

/// <summary>Turns an OpenAPI 3.0 or 3.1 document, in JSON or YAML, into a connector definition.</summary>
public static class OpenApiConnectorImporter
{
	private const int MAX_UNFILTERED = 100;
	private const int MAX_OPERATIONS = 1000;

	/// <summary>Imports the operations of a document.</summary>
	/// <param name="document">The document, in UTF-8. It is the only resource read: references outside it are not followed.</param>
	/// <param name="options">The name and version of the connector and the operations to take.</param>
	/// <returns>The definition, or the errors that stopped the import.</returns>
	/// <remarks>The document is treated as hostile: its size, depth, number of values and YAML anchors are limited while it is read.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="IOException">Thrown when the document cannot be read from its stream.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The reader of a hostile document can fail in any way, and the result says so.")]
	public static OpenApiImportResult Import(Stream document, OpenApiImportOptions options)
	{
		ArgumentNullException.ThrowIfNull(document);
		ArgumentNullException.ThrowIfNull(options);

		OpenApiReport report = new();
		try
		{
			CheckOptions(options);
			JsonObject tree = OpenApiDocumentReader.Read(document);
			CheckVersion(tree);
			OpenApiReferences.Neutralize(tree, report);
			(RestConnectorDefinition definition, string text) = Build(Parse(tree, report), options, report);
			return new OpenApiImportResult { Definition = definition, Document = text, Warnings = report.Warnings, AuthenticationHints = report.Hints };
		}
		catch (OpenApiRefusedException refused)
		{
			return Failed(refused.Message, report);
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException or IOException))
		{
			// The message of anything else could quote the document.
			return Failed($"the document could not be read as OpenAPI ({exception.GetType().Name}).", report);
		}
	}

	private static OpenApiImportResult Failed(string error, OpenApiReport report)
		=> new() { Errors = [error], Warnings = report.Warnings, AuthenticationHints = report.Hints };

	private static void CheckOptions(OpenApiImportOptions options)
	{
		try
		{
			RestDefinitionRules.Check(Connector(options, null, null, new Dictionary<string, RestOperationDefinition>
			{
				["any"] = new() { Method = "GET", Path = "any" },
			}));
		}
		catch (RestConnectorDefinitionException refused)
		{
			throw new OpenApiRefusedException(refused.Message);
		}
	}

	private static void CheckVersion(JsonObject tree)
	{
		string version = tree["openapi"] is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : string.Empty;
		if (!version.StartsWith("3.0", StringComparison.Ordinal) && !version.StartsWith("3.1", StringComparison.Ordinal))
		{
			throw new OpenApiRefusedException("only OpenAPI 3.0 and 3.1 documents are imported.");
		}
	}

	private static OpenApiDocument Parse(JsonObject tree, OpenApiReport report)
	{
		OpenApiReaderSettings settings = new() { LoadExternalRefs = false, RuleSet = ValidationRuleSet.GetEmptyRuleSet() };
		ReadResult read = OpenApiDocument.Parse(tree.ToJsonString(), "json", settings);
		foreach (OpenApiError error in (read.Diagnostic?.Errors ?? []).Take(10))
		{
			// The pointer says where; the message is left out, as it can quote a value.
			report.Warn($"the OpenAPI reader reports a problem at '{OpenApiReport.Name(error.Pointer)}'.");
		}

		return read.Document ?? throw new OpenApiRefusedException("the document could not be read as OpenAPI.");
	}

	private static RestConnectorDefinition Connector(
		OpenApiImportOptions options, string? title, string? description, Dictionary<string, RestOperationDefinition> operations) => new()
		{
			Format = 1,
			Name = options.Name,
			Version = options.Version,
			Title = title,
			Description = description,
			ConnectionType = "http",
			Operations = operations,
		};

	private static (RestConnectorDefinition Definition, string Text) Build(OpenApiDocument source, OpenApiImportOptions options, OpenApiReport report)
	{
		if (source.Servers is { Count: > 0 })
		{
			report.Warn("the server addresses of the document are not taken: the base address belongs to the connection.");
		}

		if (source.Webhooks is { Count: > 0 })
		{
			report.Warn("the webhooks of the document are left out.");
		}

		(HashSet<string> keyHeaders, HashSet<string> keyParameters) = OpenApiAuthentication.Describe(source, report);
		OpenApiOperationMapper mapper = new(report, new OpenApiSchemaMapper(report), keyHeaders, keyParameters);
		Dictionary<string, RestOperationDefinition> operations = new(StringComparer.Ordinal);
		foreach (OpenApiSelected selected in OpenApiSelection.Select(source, options.Operations, report, MAX_UNFILTERED, MAX_OPERATIONS))
		{
			string name = OpenApiSelection.UniqueName(selected, operations.ContainsKey);
			RestOperationDefinition? operation = mapper.Map(name, selected.Method, selected.Path.TrimStart('/'), selected.Item, selected.Operation);
			if (operation is null)
			{
				continue;
			}

			// The loader has the last word; an operation it refuses is left out and not the whole document.
			try
			{
				RestDefinitionRules.Check(Connector(options, null, null, new Dictionary<string, RestOperationDefinition> { [name] = operation }));
				operations.Add(name, operation);
			}
			catch (RestConnectorDefinitionException refused)
			{
				report.Warn($"'{name}' is left out: the loader refuses its '{OpenApiReport.Name(refused.Member)}'.");
			}
		}

		if (operations.Count == 0)
		{
			throw new OpenApiRefusedException("no operation of the document can be imported.");
		}

		RestConnectorDefinition definition = Connector(
			options, OpenApiReport.Text(source.Info?.Title, 100), OpenApiReport.Text(source.Info?.Description, 1000), operations);
		byte[] bytes = definition.ToUtf8Bytes();
		if (bytes.Length > RestConnectorReader.MAX_DOCUMENT_BYTES)
		{
			throw new OpenApiRefusedException("the definition is larger than 1 MiB: select fewer operations.");
		}

		return (RestConnectorReader.Parse(bytes), Encoding.UTF8.GetString(bytes));
	}
}
