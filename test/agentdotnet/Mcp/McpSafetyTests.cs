// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;
using System.Text.Json;

using ModelContextProtocol.Client;

namespace GoldBull.AgentDotNet.Mcp;

/// <summary>
/// Tests for the limits of the server, through a client.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class McpSafetyTests : IDisposable
{
	private const string SECRET = "hunter2-value";
	private const string LIBRARY = """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""";

	private readonly McpWorkspace _workspace = new();
	private readonly McpWorkspace _outside = new();

	public void Dispose()
	{
		_workspace.Dispose();
		_outside.Dispose();
	}

	[Theory]
	[InlineData("check")]
	[InlineData("affected_tests")]
	[InlineData("verify")]
	[InlineData("impact")]
	public async Task CallTool_SolutionOutsideTheWorkspace_IsNotRun(string tool)
	{
		await CreateLibraryAsync();
		await _outside.WriteAsync("<Solution />", "Other.slnx");
		McpToolSettings settings = _workspace.Settings() with { SolutionPath = Path.Join(_outside.Root, "Other.slnx") };

		await McpWorkspace.WithClientAsync(settings, async (client, cancellationToken) =>
		{
			Dictionary<string, object?> arguments = tool == "impact" ? new() { ["symbol"] = "LibType" } : [];

			using JsonDocument report = await McpWorkspace.CallAsync(client, tool, cancellationToken, arguments).ConfigureAwait(false);

			Assert.Contains("\"NotRun\"", report.RootElement.GetRawText(), StringComparison.Ordinal);
			Assert.Contains("outside the workspace", report.RootElement.GetRawText(), StringComparison.Ordinal);
		});
	}

	[Fact]
	public async Task CallTool_VerifyProjectOrTraceOutsideTheWorkspace_IsRefused()
	{
		await CreateLibraryAsync();
		await _outside.WriteAsync(LIBRARY, "Other.csproj");
		await _outside.WriteAsync("trace", "a.coyote-trace");

		await McpWorkspace.WithClientAsync(_workspace.Settings(), async (client, cancellationToken) =>
		{
			await AssertRefusedAsync(
				client,
				new() { ["project"] = Path.Join(_outside.Root, "Other.csproj") },
				"The project is not a file inside the workspace.",
				cancellationToken).ConfigureAwait(false);
			await AssertRefusedAsync(
				client,
				new() { ["project"] = "Lib.csproj", ["test"] = "Tests.Holds", ["trace"] = Path.Join(_outside.Root, "a.coyote-trace") },
				"The trace is not a file inside the workspace.",
				cancellationToken).ConfigureAwait(false);
		});
	}

	[Theory]
	[InlineData("--filter-method")]
	[InlineData("-p:CustomBeforeMicrosoftCommonTargets=x")]
	[InlineData("Tests.Holds --no-build")]
	public async Task CallTool_VerifyTestThatIsNotAMethodName_IsRefused(string test)
	{
		await CreateLibraryAsync();

		await McpWorkspace.WithClientAsync(_workspace.Settings(), (client, cancellationToken) => AssertRefusedAsync(
			client,
			new() { ["project"] = "Lib.csproj", ["test"] = test },
			"A test is named by its class and method, such as Namespace.Class.Method.",
			cancellationToken));
	}

	[Theory]
	[InlineData("check")]
	[InlineData("affected_tests")]
	public async Task CallTool_BaseRefThatIsAnOption_IsRefused(string tool)
	{
		await CreateLibraryAsync();
		string written = Path.Join(_outside.Root, "written.txt");

		await McpWorkspace.WithClientAsync(_workspace.Settings(), async (client, cancellationToken) =>
		{
			using JsonDocument report = await McpWorkspace.CallAsync(client, tool, cancellationToken, new() { ["baseRef"] = "--output=" + written }).ConfigureAwait(false);

			Assert.Contains("is not a usable base ref.", report.RootElement.GetRawText(), StringComparison.Ordinal);
			Assert.False(File.Exists(written));
		});
	}

	[Fact]
	public async Task CallTool_SecretInAnImpactId_IsRedacted()
	{
		await CreateLibraryAsync();

		await McpWorkspace.WithClientAsync(_workspace.Settings(), async (client, cancellationToken) =>
		{
			using JsonDocument report = await McpWorkspace.CallAsync(
				client,
				"impact",
				cancellationToken,
				new() { ["symbol"] = "LibType", ["id"] = "Lib|T:password=" + SECRET }).ConfigureAwait(false);

			Assert.Equal("NotFound", report.RootElement.GetProperty("status").GetString());
			Assert.DoesNotContain(SECRET, report.RootElement.GetRawText(), StringComparison.Ordinal);
		});
	}

	[Fact]
	public async Task CallTool_MoreSelectedProjectsThanTheCap_AreCounted()
	{
		const string TESTS = """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><IsTestProject>true</IsTestProject></PropertyGroup></Project>""";
		await _workspace.WriteAsync(TESTS, "One", "One.Tests.csproj");
		await _workspace.WriteAsync(TESTS, "Two", "Two.Tests.csproj");
		await _workspace.WriteAsync("""<Solution><Project Path="One/One.Tests.csproj" /><Project Path="Two/Two.Tests.csproj" /></Solution>""", "Sample.slnx");
		await _workspace.CommitAsync();
		await _workspace.WriteAsync("<Project />", "Directory.Build.props");

		await McpWorkspace.WithClientAsync(_workspace.Settings() with { MaxResults = 1 }, async (client, cancellationToken) =>
		{
			using JsonDocument report = await McpWorkspace.CallAsync(client, "affected_tests", cancellationToken, new() { ["listOnly"] = true }).ConfigureAwait(false);

			Assert.Equal(1, report.RootElement.GetProperty("selected").GetArrayLength());
			Assert.Equal(1, report.RootElement.GetProperty("omittedSelected").GetInt32());
			Assert.Equal("NotRun", report.RootElement.GetProperty("outcome").GetString());
			Assert.True(report.RootElement.GetProperty("selectionOnly").GetBoolean());
		});
	}

	// A real build and test run: the packages of the test project are restored.
	[Fact]
	public async Task CallTool_SecretInADiagnosticAndAFailure_IsRedactedInEveryResult()
	{
		string version = typeof(FactAttribute).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
		string tests = $"""
			<Project Sdk="Microsoft.NET.Sdk">
				<PropertyGroup>
					<TargetFramework>net10.0</TargetFramework>
					<OutputType>Exe</OutputType>
					<IsTestProject>true</IsTestProject>
					<UseMicrosoftTestingPlatformRunner>true</UseMicrosoftTestingPlatformRunner>
				</PropertyGroup>
				<ItemGroup>
					<PackageReference Include="xunit.v3.mtp-v2" Version="{version}" />
					<ProjectReference Include="../Lib/Lib.csproj" />
				</ItemGroup>
			</Project>
			""";
		await _workspace.WriteAsync("""{ "sdk": { "version": "10.0.100", "rollForward": "latestFeature" }, "test": { "runner": "Microsoft.Testing.Platform" } }""", "global.json");
		await _workspace.WriteAsync("bin/\nobj/\n", ".gitignore");
		await _workspace.WriteAsync("<Project><PropertyGroup><UseSharedCompilation>false</UseSharedCompilation></PropertyGroup></Project>", "Directory.Build.props");
		await _workspace.WriteAsync("<Project />", "Directory.Build.targets");
		await _workspace.WriteAsync("<Project><PropertyGroup><ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally></PropertyGroup></Project>", "Directory.Packages.props");
		await _workspace.WriteAsync("""<configuration><packageSources><clear /><add key="nuget.org" value="https://api.nuget.org/v3/index.json" /></packageSources></configuration>""", "nuget.config");
		await _workspace.WriteAsync("""<Solution><Project Path="Lib/Lib.csproj" /><Project Path="Lib.Tests/Lib.Tests.csproj" /></Solution>""", "Sample.slnx");
		await _workspace.WriteAsync(LIBRARY, "Lib", "Lib.csproj");
		await _workspace.WriteAsync("public static class LibType { }\n", "Lib", "Code.cs");
		await _workspace.WriteAsync(tests, "Lib.Tests", "Lib.Tests.csproj");
		await _workspace.CommitAsync();
		await _workspace.WriteAsync($"#error password={SECRET}\n", "Lib", "Code.cs");

		await McpWorkspace.WithClientAsync(_workspace.Settings(), async (client, cancellationToken) =>
		{
			await AssertRedactedAsync(client, "check", null, cancellationToken).ConfigureAwait(false);
			await AssertRedactedAsync(client, "affected_tests", null, cancellationToken).ConfigureAwait(false);

			await _workspace.WriteAsync("public static class LibType { }\n", "Lib", "Code.cs").ConfigureAwait(false);
			await _workspace.WriteAsync(
				$$"""public class SampleTests { [Xunit.Fact] public void Fails() => throw new System.Exception("password={{SECRET}}"); }""",
				"Lib.Tests",
				"Tests.cs").ConfigureAwait(false);

			await AssertRedactedAsync(client, "affected_tests", null, cancellationToken).ConfigureAwait(false);
			await AssertRedactedAsync(client, "verify", new() { ["project"] = "Lib.Tests/Lib.Tests.csproj" }, cancellationToken).ConfigureAwait(false);
		});
	}

	private static async Task AssertRedactedAsync(McpClient client, string tool, Dictionary<string, object?>? arguments, CancellationToken cancellationToken)
	{
		using JsonDocument report = await McpWorkspace.CallAsync(client, tool, cancellationToken, arguments).ConfigureAwait(false);
		string json = report.RootElement.GetRawText();

		Assert.Contains("password=[redacted]", json, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, json, StringComparison.Ordinal);
	}

	private static async Task AssertRefusedAsync(McpClient client, Dictionary<string, object?> arguments, string detail, CancellationToken cancellationToken)
	{
		using JsonDocument report = await McpWorkspace.CallAsync(client, "verify", cancellationToken, arguments).ConfigureAwait(false);

		Assert.Equal(nameof(CheckOutcome.NotRun), report.RootElement.GetProperty("outcome").GetString());
		Assert.Equal(detail, report.RootElement.GetProperty("detail").GetString());
	}

	private async Task CreateLibraryAsync()
	{
		await _workspace.WriteAsync(LIBRARY, "Lib.csproj").ConfigureAwait(false);
		await _workspace.WriteAsync("public static class LibType { }\n", "Code.cs").ConfigureAwait(false);
		await _workspace.WriteAsync("bin/\nobj/\n", ".gitignore").ConfigureAwait(false);
		await _workspace.WriteAsync("""<Solution><Project Path="Lib.csproj" /></Solution>""", "Sample.slnx").ConfigureAwait(false);
		await _workspace.CommitAsync().ConfigureAwait(false);
	}
}
