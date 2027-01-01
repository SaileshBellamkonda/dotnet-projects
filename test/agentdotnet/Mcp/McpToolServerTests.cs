// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.IO.Pipelines;
using System.Text.Json;

using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GoldBull.AgentDotNet.Mcp;

/// <summary>
/// Tests for the server with a client of the SDK over in-memory streams.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class McpToolServerTests : IDisposable
{
	private readonly string _root = Directory.CreateTempSubdirectory("agentdotnet-mcp-").FullName;
	private readonly string _state = Directory.CreateTempSubdirectory("agentdotnet-mcp-state-").FullName;

	public void Dispose()
	{
		Delete(_root);
		Delete(_state);
	}

	[Fact]
	public async Task ListTools_Server_OffersCheckAndAffectedTestsWithFixedParameters()
	{
		await WithClientAsync(Settings(), static async (client, cancellationToken) =>
		{
			IList<McpClientTool> tools = await client.ListToolsAsync(cancellationToken: cancellationToken).ConfigureAwait(false);

			Assert.Equal(["affected_tests", "check"], tools.Select(static tool => tool.Name).Order(StringComparer.Ordinal));
			Assert.Equal(["baseRef"], ParametersOf(tools, "check"));
			Assert.Equal(["baseRef", "listOnly"], ParametersOf(tools, "affected_tests"));
		});
	}

	[Theory]
	[InlineData("check")]
	[InlineData("affected_tests")]
	public async Task CallTool_OutsideARepository_IsNotRun(string tool)
	{
		await WithClientAsync(Settings(), async (client, cancellationToken) =>
		{
			using JsonDocument report = await CallAsync(client, tool, cancellationToken).ConfigureAwait(false);

			JsonElement result = tool == "check" ? report.RootElement.GetProperty("diagnostics") : report.RootElement;
			Assert.Equal(nameof(CheckOutcome.NotRun), result.GetProperty("outcome").GetString());
		});
	}

	[Fact]
	public async Task CallTool_Check_GivesTheOutcomeOfTheService()
	{
		await CreateRepositoryAsync();
		await File.WriteAllTextAsync(Path.Join(_root, "Broken.cs"), "public class Broken {", TestContext.Current.CancellationToken);
		McpToolSettings settings = Settings();
		CheckReport expected = await new CheckService().CheckAsync(
			new CheckRequest { Directory = _root, StateFolder = _state },
			TestContext.Current.CancellationToken);

		await WithClientAsync(settings, async (client, cancellationToken) =>
		{
			using JsonDocument report = await CallAsync(client, "check", cancellationToken).ConfigureAwait(false);

			JsonElement diagnostics = report.RootElement.GetProperty("diagnostics");
			Assert.Equal(CheckOutcome.Findings, expected.Diagnostics.Outcome);
			Assert.Equal(expected.Diagnostics.Outcome.ToString(), diagnostics.GetProperty("outcome").GetString());
			Assert.Equal(expected.Diagnostics.Groups.Count, diagnostics.GetProperty("groups").GetArrayLength());
		});
	}

	[Fact]
	public async Task CallTool_CheckWithAnArgumentThatIsNotOffered_KeepsTheWorkspaceOfTheStart()
	{
		await WithClientAsync(Settings(), async (client, cancellationToken) =>
		{
			CallToolResult result = await client.CallToolAsync(
				"check",
				new Dictionary<string, object?> { ["directory"] = Path.GetTempPath() },
				cancellationToken: cancellationToken).ConfigureAwait(false);

			using JsonDocument report = JsonDocument.Parse(Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text);
			Assert.False(report.RootElement.TryGetProperty("workspaceRoot", out _));
		});
	}

	private static IEnumerable<string> ParametersOf(IList<McpClientTool> tools, string name)
		=> tools.Single(tool => tool.Name == name).ProtocolTool.InputSchema.GetProperty("properties")
			.EnumerateObject()
			.Select(static property => property.Name)
			.Order(StringComparer.Ordinal);

	private static async Task<JsonDocument> CallAsync(McpClient client, string tool, CancellationToken cancellationToken)
	{
		CallToolResult result = await client.CallToolAsync(tool, cancellationToken: cancellationToken).ConfigureAwait(false);

		Assert.NotEqual(true, result.IsError);
		return JsonDocument.Parse(Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text);
	}

	private static async Task WithClientAsync(McpToolSettings settings, Func<McpClient, CancellationToken, Task> test)
	{
		Pipe requests = new();
		Pipe responses = new();
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		StreamServerTransport transport = new(requests.Reader.AsStream(), responses.Writer.AsStream());
		await using ConfiguredAsyncDisposable transportScope = transport.ConfigureAwait(false);
		Task server = McpToolServer.RunAsync(settings, transport, cancellationToken: stop.Token);

		try
		{
			McpClient client = await McpClient.CreateAsync(
				new StreamClientTransport(requests.Writer.AsStream(), responses.Reader.AsStream()),
				cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(false);
			await using ConfiguredAsyncDisposable clientScope = client.ConfigureAwait(false);

			await test(client, TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
		finally
		{
			await stop.CancelAsync().ConfigureAwait(false);
			await server.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}
	}

	private static void Delete(string folder)
	{
		// Git marks its object files read-only, which stops the delete on Windows.
		foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
		{
			File.SetAttributes(file, FileAttributes.Normal);
		}

		Directory.Delete(folder, true);
	}

	private McpToolSettings Settings() => new() { Directory = _root, StateFolder = _state };

	private async Task CreateRepositoryAsync()
	{
		await GitAsync("init", "--quiet").ConfigureAwait(false);
		await File.WriteAllTextAsync(
			Path.Join(_root, "Lib.csproj"),
			"""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""",
			TestContext.Current.CancellationToken).ConfigureAwait(false);
		await File.WriteAllTextAsync(Path.Join(_root, "Sample.slnx"), """<Solution><Project Path="Lib.csproj" /></Solution>""", TestContext.Current.CancellationToken).ConfigureAwait(false);
		await GitAsync("add", "--all").ConfigureAwait(false);
		await GitAsync("-c", "user.name=Test", "-c", "user.email=test@example.invalid", "-c", "commit.gpgsign=false", "commit", "--quiet", "-m", "start").ConfigureAwait(false);
	}

	private async Task GitAsync(params string[] arguments)
	{
		using Process process = Process.Start(new ProcessStartInfo("git", arguments) { WorkingDirectory = _root })!;
		await process.WaitForExitAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(0, process.ExitCode);
	}
}
