// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Workflow.Store;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Steps.Rest;

/// <summary>The validator and the importer a host registers for the workflow API, resolved as the API resolves them.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectorPublishingServicesTests
{
	private static IWorkflowConnectorValidator Validator()
		=> new ServiceCollection().AddRestConnectorPublishing().BuildServiceProvider().GetRequiredService<IWorkflowConnectorValidator>();

	private static IWorkflowConnectorImporter Importer()
		=> new ServiceCollection().AddOpenApiConnectorImport().BuildServiceProvider().GetRequiredService<IWorkflowConnectorImporter>();

	[Fact]
	public void Validate_AValidDocument_GivesWhatPublishingItAdds()
	{
		RestConnectorDefinition definition = Definitions.Load(Definitions.ValidText());

		WorkflowConnectorValidation found = Validator().Validate(Definitions.ValidText());

		Assert.Empty(found.Problems);
		Assert.Equal(definition.Name, found.Name);
		Assert.Equal(definition.Version, found.Version);
		Assert.Equal(definition.Operations.Count, found.StepCount);
		Assert.Equal(definition.Operations.Keys.Select(operation => $"RestPublished/{definition.Name}/{operation}"), found.StepNames);
		// The bytes the worker's catalogue takes: the sum over the descriptors it publishes.
		long bytes = definition.Operations.Sum(operation => Internal.RestStepCatalog.SchemaBytes(
			Internal.RestStepCatalog.Descriptor(definition, "RestPublished/x/y", operation.Value)));
		Assert.Equal(bytes, found.SchemaBytes);
	}

	[Theory]
	[InlineData("{}")]
	[InlineData("not json")]
	[InlineData("")]
	[InlineData("{\"format\":1}\u0000")]
	[InlineData("{\"name\":\"\ud800\"}")]
	public void Validate_ARefusedDocument_GivesProblemsAndNothingElse(string document)
	{
		WorkflowConnectorValidation found = Validator().Validate(document);

		Assert.NotEmpty(found.Problems);
		Assert.Null(found.Name);
		Assert.Empty(found.StepNames);
		Assert.Equal(0, found.StepCount);
	}

	[Fact]
	public void Validate_ADocumentOverOneMiB_IsRefused()
		=> Assert.Contains("1 MiB", Assert.Single(Validator().Validate(new string(' ', WorkflowConnectorLimits.MAX_DOCUMENT_BYTES + 1)).Problems), StringComparison.Ordinal);

	[Fact]
	public void Validate_ASecretInAHeader_IsRefusedWithoutRepeatingIt()
	{
		System.Text.Json.Nodes.JsonObject document = Definitions.Valid();
		string operation = document["operations"]!.AsObject().First().Key;
		document.Operation(operation)["headers"] = new System.Text.Json.Nodes.JsonObject { ["x-trace"] = "Bearer abcdefghijklmnop0123456789" };

		string problem = Assert.Single(Validator().Validate(document.ToJsonString()).Problems);

		Assert.DoesNotContain("abcdefghijklmnop", problem, StringComparison.Ordinal);
	}

	[Fact]
	public void Import_ADocument_GivesADraftTheValidatorAccepts()
	{
		using MemoryStream description = new(Encoding.UTF8.GetBytes(
			"""{"openapi":"3.0.3","info":{"title":"Invented","version":"1"},"paths":{"/things/{id}":{"get":{"operationId":"getThing","parameters":[{"name":"id","in":"path","required":true,"schema":{"type":"string"}}],"responses":{"200":{"description":"ok"}}}}}}"""));

		WorkflowConnectorImport imported = Importer().Import(description, new WorkflowConnectorImportOptions { Name = "things", Version = 3 });

		Assert.Empty(imported.Errors);
		WorkflowConnectorValidation found = Validator().Validate(imported.Document!);
		Assert.Empty(found.Problems);
		Assert.Equal("things", found.Name);
		Assert.Equal(3, found.Version);
		Assert.Equal(["RestPublished/things/getThing"], found.StepNames);
	}

	[Fact]
	public void Import_ARefusedDocument_GivesErrorsAndNoDraft()
	{
		using MemoryStream description = new("a: &x 1\nb: *x\n"u8.ToArray());

		WorkflowConnectorImport imported = Importer().Import(description, new WorkflowConnectorImportOptions { Name = "things" });

		Assert.NotEmpty(imported.Errors);
		Assert.Null(imported.Document);
	}
}
