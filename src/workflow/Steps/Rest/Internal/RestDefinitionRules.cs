// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.Workflow.Steps.Rest.Internal;

/// <summary>Checks what the JSON shape of a definition does not: the values of the header and of each operation.</summary>
internal static partial class RestDefinitionRules
{
	internal const int MAX_CONNECTOR_NAME = 64;
	internal const int MAX_OPERATION_NAME = 128;

	private const int MAX_TITLE = 100;
	private const int MAX_DESCRIPTION = 1000;
	private const int MAX_OPERATIONS = 1000;
	private const int MAX_MEMBER_IN_MESSAGE = 200;

	internal static void Check(RestConnectorDefinition definition)
	{
		Require(definition.Format == 1, null, "format", "the only known format is 1.");
		Require(IsName(definition.Name, MAX_CONNECTOR_NAME), null, "name", "a name is 1 to 64 letters, digits, '-' and '_'.");
		// Its built-in steps would be Rest/RestPublished/..., which reads as the step of a published connector.
		Require(!string.Equals(definition.Name, "RestPublished", StringComparison.OrdinalIgnoreCase), null, "name", "the name is reserved.");
		Require(definition.Version >= 1, null, "version", "a version is a number from 1.");
		CheckText(definition.Title, MAX_TITLE, null, "title");
		CheckText(definition.Description, MAX_DESCRIPTION, null, "description");
		Require(definition.ConnectionType == "http", null, "connectionType", "only 'http' connections are supported.");
		Require(definition.Operations is { Count: >= 1 and <= MAX_OPERATIONS }, null, "operations", "a connector has 1 to 1000 operations.");

		// Require throws for what is null here and below.
		foreach ((string name, RestOperationDefinition operation) in definition.Operations!)
		{
			Require(IsName(name, MAX_OPERATION_NAME), null, "operations", "the name of an operation is 1 to 128 letters, digits, '-' and '_'.");
			Require(operation is not null, name, "operations", "an operation is an object.");
			CheckText(operation!.Label, MAX_TITLE, name, "label");
			CheckText(operation.Description, MAX_DESCRIPTION, name, "description");
			RestOperationRules.Check(name, operation);
		}
	}

	internal static bool IsName(string? name, int longest) => name is not null && name.Length <= longest && Name().IsMatch(name);

	internal static string Capped(string member) => member.Length <= MAX_MEMBER_IN_MESSAGE ? member : member[..MAX_MEMBER_IN_MESSAGE];

	internal static void Require(bool holds, string? operation, string member, string problem)
	{
		if (!holds)
		{
			throw new RestConnectorDefinitionException(operation, Capped(member), problem);
		}
	}

	private static void CheckText(string? text, int longest, string? operation, string member)
		=> Require(text is null || text.Length <= longest, operation, member, $"the text is longer than {longest} characters.");

	[GeneratedRegex(@"^[A-Za-z0-9_-]+\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
	private static partial Regex Name();
}
