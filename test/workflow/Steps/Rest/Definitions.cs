// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Rest;

/// <summary>Builds documents for the loader tests from the embedded valid one.</summary>
internal static class Definitions
{
	/// <summary>The resource name of the valid document.</summary>
	internal const string RESOURCE = "GoldBull.Workflow.Steps.Rest.Definitions.crm.json";

	internal static string ValidText()
	{
		using Stream stream = typeof(Definitions).Assembly.GetManifestResourceStream(RESOURCE)!;
		using StreamReader reader = new(stream, Encoding.UTF8);
		return reader.ReadToEnd();
	}

	internal static JsonObject Valid() => JsonNode.Parse(ValidText())!.AsObject();

	internal static JsonObject Operation(this JsonObject document, string name) => document["operations"]![name]!.AsObject();

	internal static RestConnectorDefinition Load(string text)
	{
		using MemoryStream stream = new(Encoding.UTF8.GetBytes(text));
		return RestConnectorDefinition.Load(stream);
	}

	internal static RestConnectorDefinition Load(JsonObject document) => Load(document.ToJsonString());

	internal static RestConnectorDefinitionException Refused(string text) => Assert.Throws<RestConnectorDefinitionException>(() => Load(text));

	/// <summary>Changes the valid document and expects the loader to refuse the given member of the given operation.</summary>
	internal static RestConnectorDefinitionException Refused(Action<JsonObject> change, string? operation, string member)
	{
		JsonObject document = Valid();
		change(document);
		RestConnectorDefinitionException refusal = Refused(document.ToJsonString());
		Assert.Equal(operation, refusal.Operation);
		Assert.Equal(member, refusal.Member);
		return refusal;
	}
}
