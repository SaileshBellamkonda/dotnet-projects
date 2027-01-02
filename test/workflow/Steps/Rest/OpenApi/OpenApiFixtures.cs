// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;

namespace GoldBull.Workflow.Steps.Rest.OpenApi;

/// <summary>Imports the fixtures of this folder and documents written by a test.</summary>
internal static class OpenApiFixtures
{
	public static readonly string[] Names = ["depot.yaml", "library.json", "unsupported.yaml", "references.yaml", "laughs.yaml"];

	public static byte[] Bytes(string fixture)
	{
		using Stream resource = typeof(OpenApiFixtures).Assembly.GetManifestResourceStream(
			$"{typeof(OpenApiFixtures).Namespace}.Fixtures.{fixture}")!;
		using MemoryStream bytes = new();
		resource.CopyTo(bytes);
		return bytes.ToArray();
	}

	public static OpenApiImportResult Import(string fixture, params string[] operations) => ImportBytes(Bytes(fixture), operations);

	public static OpenApiImportResult ImportText(string text, params string[] operations) => ImportBytes(Encoding.UTF8.GetBytes(text), operations);

	public static OpenApiImportResult ImportBytes(byte[] document, params string[] operations)
	{
		using MemoryStream stream = new(document);
		return OpenApiConnectorImporter.Import(stream, new OpenApiImportOptions { Name = "depot", Operations = operations });
	}

	/// <summary>A document with these paths, given as the members of a JSON object.</summary>
	public static string Document(string paths, string components = "{}")
		=> $$"""{"openapi":"3.0.3","info":{"title":"t","version":"1"},"paths":{ {{paths}} },"components":{{components}}}""";

	public static RestOperationDefinition Operation(this OpenApiImportResult result, string name)
	{
		Assert.Empty(result.Errors);
		return result.Definition!.Operations[name];
	}

	public static string Json(this JsonElement? schema) => JsonSerializer.Serialize(schema!.Value);

	public static void AssertJson(string expected, JsonElement? actual)
		=> Assert.True(JsonElement.DeepEquals(JsonElement.Parse(expected), actual!.Value), actual.Json());
}
