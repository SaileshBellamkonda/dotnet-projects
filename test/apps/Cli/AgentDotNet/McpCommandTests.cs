// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Reflection;
using System.Text.Json;

namespace GoldBull.Apps.Cli.AgentDotNet;

/// <summary>
/// Tests for the <c>mcp</c> command as a process, which speaks the protocol on the real standard streams.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class McpCommandTests : IDisposable
{
	private const string NOISE = "noise-from-evaluation";

	private readonly string _root = Directory.CreateTempSubdirectory("agentdotnet-mcp-").FullName;
	private readonly string _state = Directory.CreateTempSubdirectory("agentdotnet-state-").FullName;

	public void Dispose()
	{
		Delete(_root);
		Delete(_state);
	}

	// The projects write to the console while MSBuild evaluates them, which happens inside the server.
	[Fact]
	public async Task RunAsync_BuildLoadAndTestRun_PutOnlyProtocolMessagesOnStandardOutput()
	{
		await CreateSolutionAsync();
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromMinutes(10));
		ProcessStartInfo start = new(
			Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet",
			[typeof(ToolApplication).Assembly.Location, "mcp", "--directory", _root, "--state-folder", _state, "--max-parallelism", "2"])
		{
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};
		start.Environment["MSBUILDENABLEALLPROPERTYFUNCTIONS"] = "1";

		using Process server = Process.Start(start)!;
		try
		{
			Task<string> error = server.StandardError.ReadToEndAsync(limit.Token);
			await SendAsync(server, """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""", limit.Token);
			_ = await ReadResponseAsync(server, 1, limit.Token);
			await SendAsync(server, """{"jsonrpc":"2.0","method":"notifications/initialized"}""", limit.Token);

			string[] calls =
			[
				"""{"name":"check","arguments":{}}""",
				"""{"name":"impact","arguments":{"symbol":"LibType"}}""",
				"""{"name":"affected_tests","arguments":{}}""",
			];
			List<string> results = [];
			for (int index = 0; index < calls.Length; index++)
			{
				await SendAsync(server, $$"""{"jsonrpc":"2.0","id":{{index + 2}},"method":"tools/call","params":{{calls[index]}}}""", limit.Token);
				results.Add(await ReadResponseAsync(server, index + 2, limit.Token));
			}

			server.StandardInput.Close();
			string rest = await server.StandardOutput.ReadToEndAsync(limit.Token);
			await server.WaitForExitAsync(limit.Token);

			Assert.All(rest.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), static line => AssertMessage(line));
			string log = await error.ConfigureAwait(true);
			Assert.Contains(NOISE, log, StringComparison.Ordinal);
			Assert.Contains("Listed", results[1], StringComparison.Ordinal);
			Assert.Contains("passed", results[2], StringComparison.Ordinal);
		}
		finally
		{
			if (!server.HasExited)
			{
				server.Kill(entireProcessTree: true);
			}
		}
	}

	private static async Task SendAsync(Process server, string message, CancellationToken cancellationToken)
	{
		await server.StandardInput.WriteLineAsync(message.AsMemory(), cancellationToken).ConfigureAwait(false);
		await server.StandardInput.FlushAsync(cancellationToken).ConfigureAwait(false);
	}

	// Every line up to the answer has to be a message of the protocol.
	private static async Task<string> ReadResponseAsync(Process server, int id, CancellationToken cancellationToken)
	{
		while (true)
		{
			string? line = await server.StandardOutput.ReadLineAsync(cancellationToken).ConfigureAwait(false);
			Assert.NotNull(line);
			if (AssertMessage(line) == id)
			{
				return line;
			}
		}
	}

	private static int? AssertMessage(string line)
	{
		Assert.True(line.StartsWith('{'), line);
		using JsonDocument message = JsonDocument.Parse(line);
		Assert.Equal("2.0", message.RootElement.GetProperty("jsonrpc").GetString());
		return message.RootElement.TryGetProperty("id", out JsonElement id) ? id.GetInt32() : null;
	}

	private static void Delete(string folder)
	{
		// Git marks its object files read-only, and a build server can still hold a file on Windows.
		try
		{
			foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
			{
				File.SetAttributes(file, FileAttributes.Normal);
			}

			Directory.Delete(folder, true);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
		}
	}

	private async Task CreateSolutionAsync()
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
		const string PROPS = """
			<Project>
				<PropertyGroup>
					<UseSharedCompilation>false</UseSharedCompilation>
					<Noise>$([System.Console]::WriteLine('noise-from-evaluation'))</Noise>
				</PropertyGroup>
			</Project>
			""";
		await WriteAsync("""{ "sdk": { "version": "10.0.100", "rollForward": "latestFeature" }, "test": { "runner": "Microsoft.Testing.Platform" } }""", "global.json").ConfigureAwait(false);
		await WriteAsync("bin/\nobj/\n", ".gitignore").ConfigureAwait(false);
		await WriteAsync(PROPS, "Directory.Build.props").ConfigureAwait(false);
		await WriteAsync("<Project />", "Directory.Build.targets").ConfigureAwait(false);
		await WriteAsync("<Project><PropertyGroup><ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally></PropertyGroup></Project>", "Directory.Packages.props").ConfigureAwait(false);
		await WriteAsync("""<configuration><packageSources><clear /><add key="nuget.org" value="https://api.nuget.org/v3/index.json" /></packageSources></configuration>""", "nuget.config").ConfigureAwait(false);
		await WriteAsync("""<Solution><Project Path="Lib/Lib.csproj" /><Project Path="Lib.Tests/Lib.Tests.csproj" /></Solution>""", "Sample.slnx").ConfigureAwait(false);
		await WriteAsync("""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""", "Lib", "Lib.csproj").ConfigureAwait(false);
		await WriteAsync("public static class LibType { }\n", "Lib", "Code.cs").ConfigureAwait(false);
		await WriteAsync(tests, "Lib.Tests", "Lib.Tests.csproj").ConfigureAwait(false);
		await WriteAsync("public class SampleTests { [Xunit.Fact] public void Holds() => Xunit.Assert.NotNull(typeof(LibType)); }\n", "Lib.Tests", "Tests.cs").ConfigureAwait(false);
		await GitAsync("init", "--quiet").ConfigureAwait(false);
		await GitAsync("add", "--all").ConfigureAwait(false);
		await GitAsync("-c", "user.name=Test", "-c", "user.email=test@example.invalid", "-c", "commit.gpgsign=false", "commit", "--quiet", "-m", "start").ConfigureAwait(false);

		// A change of the library gives check and affected_tests something to build and run.
		await WriteAsync("public static class LibType { } // changed\n", "Lib", "Code.cs").ConfigureAwait(false);
	}

	private async Task WriteAsync(string content, params string[] segments)
	{
		string path = Path.Join([_root, .. segments]);
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		await File.WriteAllTextAsync(path, content, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private async Task GitAsync(params string[] arguments)
	{
		using Process process = Process.Start(new ProcessStartInfo("git", arguments) { WorkingDirectory = _root })!;
		await process.WaitForExitAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(0, process.ExitCode);
	}
}
