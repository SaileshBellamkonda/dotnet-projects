// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using static GoldBull.Workflow.Steps.Rest.OpenApi.OpenApiFixtures;

namespace GoldBull.Workflow.Steps.Rest.OpenApi;

// What the caller is told, and the two promises of a result: it loads, and it holds no credential or sample value.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OpenApiReportTests
{
	private const string MARKER = "zq9";

	public static TheoryData<string> Fixtures => [.. OpenApiFixtures.Names];

	[Theory]
	[MemberData(nameof(Fixtures))]
	public void Import_EveryFixture_LoadsAsItIsReturnedAndHoldsNoMarker(string fixture)
	{
		OpenApiImportResult result = Import(fixture);

		Assert.All(result.Warnings.Concat(result.Errors).Concat(result.AuthenticationHints), line => Assert.DoesNotContain(MARKER, line, StringComparison.Ordinal));
		if (result.Definition is null)
		{
			Assert.NotEmpty(result.Errors);
			return;
		}

		using MemoryStream document = new(Encoding.UTF8.GetBytes(result.Document!));
		Assert.Equal(result.Definition, RestConnectorDefinition.Load(document));
		new WorkflowWorkerBuilder(new ServiceCollection()).AddRestConnector(result.Definition);
		Assert.DoesNotContain(MARKER, result.Document, StringComparison.Ordinal);
	}

	[Fact]
	public void Import_SecuritySchemes_BecomeHintsWithoutValues()
	{
		OpenApiImportResult result = Import("unsupported.yaml");

		string hints = string.Join('\n', result.AuthenticationHints);
		foreach (string setting in (string[])["Auth:Kind=ApiKey", "Auth:QueryParameter=api_key", "Auth:Header=X-Api-Key", "Auth:Kind=Bearer", "Auth:Kind=Basic", "Auth:Kind=OAuth2"])
		{
			Assert.Contains(setting, hints, StringComparison.Ordinal);
		}

		Assert.Contains("cookie", hints, StringComparison.Ordinal);
		Assert.DoesNotContain("https://", hints, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("callbacks")]
	[InlineData("cookie")]
	[InlineData("multipart")]
	[InlineData("header 'Authorization'")]
	[InlineData("header 'X-Api-Key'")]
	[InlineData("header 'X-Forwarded-For'")]
	[InlineData("'ids'")]
	[InlineData("trace")]
	public void Import_WhatIsLeftOut_IsNamed(string part)
		=> Assert.Contains(Import("unsupported.yaml").Warnings, warning => warning.Contains(part, StringComparison.OrdinalIgnoreCase));

	[Fact]
	public void Import_ServerAddress_IsNotTakenAndSaidSo()
		=> Assert.Contains(Import("depot.yaml").Warnings, warning => warning.Contains("server", StringComparison.Ordinal));

	[Fact]
	public void Import_LongTextsAndSecretsInThem_AreCutOrDropped()
	{
		const string SECRET = "ghp_zq9zq9zq9zq9zq9zq9zq9zq9";
		string document = Document(
			"""
			"/a":{"get":{"operationId":"a","summary":"LONG","description":"use SECRET","parameters":[
				{"name":"q","in":"query","description":"Bearer SECRET","schema":{"type":"string","enum":["SECRET"]}},
				{"name":"NAME","in":"cookie","schema":{"type":"string"}}],"responses":{}}}
			"""
			.Replace("LONG", new string('s', 300), StringComparison.Ordinal)
			.Replace("NAME", new string('n', 300), StringComparison.Ordinal)
			.Replace("SECRET", SECRET, StringComparison.Ordinal));

		OpenApiImportResult result = ImportText(document);

		Assert.Equal(100, result.Operation("a").Label!.Length);
		Assert.DoesNotContain(MARKER, result.Document, StringComparison.Ordinal);
		Assert.All(result.Warnings, warning => Assert.True(warning.Length < 400, warning));
	}
}
