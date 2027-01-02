// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace GoldBull.AgentDotNet.Mcp;

/// <summary>
/// Tests for the server with a client of the SDK over in-memory streams.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class McpToolServerTests : IDisposable
{
	private readonly McpWorkspace _workspace = new();

	public void Dispose() => _workspace.Dispose();

	[Fact]
	public async Task ListTools_Server_OffersExactlySixToolsWithFixedParameters()
	{
		await McpWorkspace.WithClientAsync(_workspace.Settings(), static async (client, cancellationToken) =>
		{
			IList<McpClientTool> tools = await client.ListToolsAsync(cancellationToken: cancellationToken).ConfigureAwait(false);

			Assert.Equal(["affected_tests", "change_signature", "check", "impact", "rename", "verify"], tools.Select(static tool => tool.Name).Order(StringComparer.Ordinal));
			Assert.Equal(["baseRef"], ParametersOf(tools, "check"));
			Assert.Equal(["baseRef", "listOnly", "project", "testClass"], ParametersOf(tools, "affected_tests"));
			Assert.Equal(["project", "seed", "test", "trace"], ParametersOf(tools, "verify"));
			Assert.Equal(["id", "symbol"], ParametersOf(tools, "impact"));
			Assert.Equal(["id", "newName", "previewId", "symbol"], ParametersOf(tools, "rename"));
			Assert.Equal(["id", "parameters", "previewId", "symbol"], ParametersOf(tools, "change_signature"));

			// Only text and switches: no list or object that could carry arguments or an environment.
			foreach (JsonProperty parameter in tools.SelectMany(static tool => tool.ProtocolTool.InputSchema.GetProperty("properties").EnumerateObject()))
			{
				string type = parameter.Value.GetProperty("type").GetRawText();
				Assert.True(!type.Contains("object", StringComparison.Ordinal) && !type.Contains("array", StringComparison.Ordinal), parameter.Name);
			}
		});
	}

	[Theory]
	[InlineData("check")]
	[InlineData("affected_tests")]
	[InlineData("verify")]
	public async Task CallTool_OutsideARepository_IsNotRun(string tool)
	{
		await McpWorkspace.WithClientAsync(_workspace.Settings(), async (client, cancellationToken) =>
		{
			using JsonDocument report = await McpWorkspace.CallAsync(client, tool, cancellationToken).ConfigureAwait(false);

			JsonElement result = tool == "check" ? report.RootElement.GetProperty("diagnostics") : report.RootElement;
			Assert.Equal(nameof(CheckOutcome.NotRun), result.GetProperty("outcome").GetString());
		});
	}

	[Fact]
	public async Task CallTool_Check_GivesTheOutcomeOfTheService()
	{
		await CreateRepositoryAsync();
		await _workspace.WriteAsync("public class Broken {", "Broken.cs");
		McpToolSettings settings = _workspace.Settings();
		CheckReport expected = await new CheckService().CheckAsync(
			new CheckRequest { Directory = _workspace.Root, StateFolder = _workspace.State },
			TestContext.Current.CancellationToken);

		await McpWorkspace.WithClientAsync(settings, async (client, cancellationToken) =>
		{
			using JsonDocument report = await McpWorkspace.CallAsync(client, "check", cancellationToken).ConfigureAwait(false);

			JsonElement diagnostics = report.RootElement.GetProperty("diagnostics");
			Assert.Equal(CheckOutcome.Findings, expected.Diagnostics.Outcome);
			Assert.Equal(expected.Diagnostics.Outcome.ToString(), diagnostics.GetProperty("outcome").GetString());
			Assert.Equal(expected.Diagnostics.Groups.Count, diagnostics.GetProperty("groups").GetArrayLength());
		});
	}

	[Fact]
	public async Task CallTool_CheckWithAnArgumentThatIsNotOffered_KeepsTheWorkspaceOfTheStart()
	{
		await McpWorkspace.WithClientAsync(_workspace.Settings(), async (client, cancellationToken) =>
		{
			CallToolResult result = await client.CallToolAsync(
				"check",
				new Dictionary<string, object?> { ["directory"] = Path.GetTempPath() },
				cancellationToken: cancellationToken).ConfigureAwait(false);

			using JsonDocument report = JsonDocument.Parse(Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text);
			Assert.False(report.RootElement.TryGetProperty("workspaceRoot", out _));
		});
	}

	[Fact]
	public async Task CallTool_ImpactOfAUsedType_ListsTheMemberThatUsesIt()
	{
		await _workspace.WriteAsync("public static class LibType { }\n\npublic static class User\n{\n\tpublic static string Use() => nameof(LibType);\n}\n", "Code.cs");
		await CreateRepositoryAsync();
		await _workspace.RunAsync("dotnet", "restore", "Lib.csproj");

		await McpWorkspace.WithClientAsync(_workspace.Settings(), async (client, cancellationToken) =>
		{
			using JsonDocument report = await McpWorkspace.CallAsync(client, "impact", cancellationToken, new() { ["symbol"] = "LibType" }).ConfigureAwait(false);

			Assert.Equal("Listed", report.RootElement.GetProperty("status").GetString());
			Assert.Contains("Use", report.RootElement.GetProperty("members").GetRawText(), StringComparison.Ordinal);
		});
	}

	[Fact]
	public async Task CallTool_Rename_WritesOnlyWithThePreviewIdOfASecondCall()
	{
		const string CODE = "public static class LibType { }\n\npublic static class User\n{\n\tpublic static string Use() => nameof(LibType);\n}\n";
		await _workspace.WriteAsync(CODE, "Code.cs");
		await CreateRepositoryAsync();
		await _workspace.RunAsync("dotnet", "restore", "Lib.csproj");
		string file = Path.Join(_workspace.Root, "Code.cs");

		await McpWorkspace.WithClientAsync(_workspace.Settings(), async (client, cancellationToken) =>
		{
			Dictionary<string, object?> arguments = new() { ["symbol"] = "LibType", ["newName"] = "Renamed" };
			using JsonDocument preview = await McpWorkspace.CallAsync(client, "rename", cancellationToken, arguments).ConfigureAwait(false);

			Assert.Equal("Previewed", preview.RootElement.GetProperty("status").GetString());
			Assert.Equal(CODE, await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false));

			arguments["previewId"] = "0000000000000000";
			using JsonDocument stale = await McpWorkspace.CallAsync(client, "rename", cancellationToken, arguments).ConfigureAwait(false);

			Assert.Equal("Refused", stale.RootElement.GetProperty("status").GetString());
			Assert.Equal(CODE, await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false));

			arguments["previewId"] = preview.RootElement.GetProperty("previewId").GetString();
			using JsonDocument applied = await McpWorkspace.CallAsync(client, "rename", cancellationToken, arguments).ConfigureAwait(false);

			Assert.Equal("Applied", applied.RootElement.GetProperty("status").GetString());
			Assert.Equal(CODE.Replace("LibType", "Renamed", StringComparison.Ordinal), await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false));
		});
	}

	[Fact]
	public async Task CallTool_ImpactOnCodeWithACompileError_IsNotComplete()
	{
		await _workspace.WriteAsync("public static class LibType\n{\n\tpublic static void Run() => Missing.Call();\n}\n", "Code.cs");
		await CreateRepositoryAsync();
		await _workspace.RunAsync("dotnet", "restore", "Lib.csproj");

		await McpWorkspace.WithClientAsync(_workspace.Settings(), async (client, cancellationToken) =>
		{
			using JsonDocument report = await McpWorkspace.CallAsync(client, "impact", cancellationToken, new() { ["symbol"] = "LibType" }).ConfigureAwait(false);

			Assert.False(report.RootElement.GetProperty("isComplete").GetBoolean());
			Assert.Contains("compile errors", report.RootElement.GetProperty("unknownProjects").GetRawText(), StringComparison.Ordinal);
		});
	}

	private static IEnumerable<string> ParametersOf(IList<McpClientTool> tools, string name)
		=> tools.Single(tool => tool.Name == name).ProtocolTool.InputSchema.GetProperty("properties")
			.EnumerateObject()
			.Select(static property => property.Name)
			.Order(StringComparer.Ordinal);

	private async Task CreateRepositoryAsync()
	{
		await _workspace.WriteAsync(
			"""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""",
			"Lib.csproj").ConfigureAwait(false);
		await _workspace.WriteAsync("""<Solution><Project Path="Lib.csproj" /></Solution>""", "Sample.slnx").ConfigureAwait(false);
		await _workspace.CommitAsync().ConfigureAwait(false);
	}
}
