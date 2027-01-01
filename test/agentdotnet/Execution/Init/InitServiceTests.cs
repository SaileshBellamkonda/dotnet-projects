// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;

using GoldBull.AgentDotNet.Execution.Changes;

namespace GoldBull.AgentDotNet.Execution.Init;

/// <summary>
/// Tests for <see cref="InitService"/> on scratch repositories.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InitServiceTests : IAsyncLifetime
{
	private const string PROJECT = "<Project Sdk=\"Microsoft.NET.Sdk\">\r\n\t<!-- keep </Project> -->\r\n\t<PropertyGroup>\r\n\t\t<TargetFramework>net10.0</TargetFramework>\r\n\t</PropertyGroup>\r\n</Project>\r\n";
	private const string PACKAGE = "GoldBull.AgentDotNet.Analyzers";
	private const string SETTINGS = ".claude/settings.json";
	private const string SKILL = ".claude/skills/agentdotnet/SKILL.md";

	private TemporaryRepository _repository = null!;

	public async ValueTask InitializeAsync()
	{
		_repository = await TemporaryRepository.CreateAsync().ConfigureAwait(false);
		_repository.WriteFile("""<Solution><Project Path="Lib/Lib.csproj" /></Solution>""", "Sample.slnx");
		_repository.WriteFile(PROJECT, "Lib", "Lib.csproj");
	}

	public ValueTask DisposeAsync()
	{
		_repository.Dispose();
		return ValueTask.CompletedTask;
	}

	[Fact]
	public async Task InitAsync_VersionInTheProject_KeepsTheFileAndASecondRunChangesNothing()
	{
		string path = _repository.FullPath("Lib", "Lib.csproj");
		await File.WriteAllTextAsync(path, PROJECT, new UTF8Encoding(true), TestContext.Current.CancellationToken);

		InitReport report = await InitAsync(Request());

		Assert.Equal(InitOutcome.Completed, report.Outcome);
		Assert.Equal(["Lib/Lib.csproj"], report.ChangedFiles);
		byte[] written = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
		Assert.Equal(Encoding.UTF8.Preamble.ToArray(), written[..3]);
		string text = Encoding.UTF8.GetString(written.AsSpan(3));
		Assert.Contains($"\t\t<PackageReference Include=\"{PACKAGE}\" Version=\"9.9.9\" PrivateAssets=\"all\" />\r\n", text, StringComparison.Ordinal);
		Assert.Equal(PROJECT, RemoveAddedGroup(text));
		Assert.DoesNotContain("\n", text.Replace("\r\n", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);

		InitReport second = await InitAsync(Request());

		Assert.Empty(second.ChangedFiles);
		Assert.Equal(written, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task InitAsync_CentralVersions_WritesTheVersionToThePackagesFile()
	{
		_repository.WriteFile(
			"<Project>\n  <PropertyGroup>\n    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>\n  </PropertyGroup>\n</Project>\n",
			"Directory.Packages.props");

		InitReport report = await InitAsync(Request() with { Annotations = true });

		Assert.Equal(["Lib/Lib.csproj", "Directory.Packages.props"], report.ChangedFiles);
		string project = await ReadAsync("Lib/Lib.csproj");
		Assert.Contains($"<PackageReference Include=\"{PACKAGE}\" PrivateAssets=\"all\" />", project, StringComparison.Ordinal);
		Assert.Contains("GoldBull.AgentDotNet.Annotations", project, StringComparison.Ordinal);
		string versions = await ReadAsync("Directory.Packages.props");
		Assert.Contains($"    <PackageVersion Include=\"{PACKAGE}\" Version=\"9.9.9\" />\n", versions, StringComparison.Ordinal);
		Assert.Empty((await InitAsync(Request() with { Annotations = true })).ChangedFiles);
	}

	[Theory]
	[InlineData("../Elsewhere/Lib.csproj")]
	[InlineData("Lib/Missing.csproj")]
	public async Task InitAsync_RefusedPath_ChangesNothing(string refused)
	{
		InitReport report = await InitAsync(Request() with { Projects = ["Lib/Lib.csproj", refused], ClaudeHooks = true });

		Assert.Equal(InitOutcome.NotRun, report.Outcome);
		_ = Assert.Single(report.Problems);
		Assert.Equal(PROJECT, await ReadAsync("Lib/Lib.csproj"));
		Assert.False(File.Exists(_repository.FullPath(SETTINGS)));
	}

	[Fact]
	public async Task InitAsync_NoProject_ListsTheProjectsAndChangesNothing()
	{
		InitReport report = await InitAsync(Request() with { Projects = [], ClaudeHooks = true, ClaudeSkill = true });

		Assert.Equal(InitOutcome.Listed, report.Outcome);
		Assert.Equal(["Lib/Lib.csproj"], report.Projects);
		Assert.False(Directory.Exists(_repository.FullPath(".claude")));
	}

	[Fact]
	public async Task InitAsync_WithoutTheClaudeOptions_WritesNoClaudeFile()
	{
		_ = await InitAsync(Request());

		Assert.False(Directory.Exists(_repository.FullPath(".claude")));
	}

	[Fact]
	public async Task InitAsync_ClaudeHooks_MergesTheSettingsAndKeepsACopy()
	{
		const string previous = """
			{
				"permissions": { "allow": ["Read"] },
				"hooks": {
					"PreToolUse": [],
					"Stop": [ { "hooks": [ { "type": "command", "command": "other.sh" } ] } ]
				}
			}

			""";
		_repository.WriteFile(previous, ".claude", "settings.json");
		InitRequest request = Request() with
		{
			ClaudeHooks = true,
			SolutionPath = "Sample.slnx",
			Settings = new ExecutionSettings { CommandPrefix = ["gate", "--"], MaxParallelism = 2 },
		};

		InitReport report = await InitAsync(request);

		Assert.Contains(SETTINGS, report.ChangedFiles);
		Assert.Equal(previous, await ReadAsync(SETTINGS + ".bak"));
		using (JsonDocument settings = JsonDocument.Parse(await ReadAsync(SETTINGS)))
		{
			Assert.Equal("Read", settings.RootElement.GetProperty("permissions").GetProperty("allow")[0].GetString());
			Assert.Equal(0, settings.RootElement.GetProperty("hooks").GetProperty("PreToolUse").GetArrayLength());
			JsonElement stop = settings.RootElement.GetProperty("hooks").GetProperty("Stop");
			Assert.Equal(2, stop.GetArrayLength());
			Assert.Equal("other.sh", stop[0].GetProperty("hooks")[0].GetProperty("command").GetString());
			JsonElement handler = stop[1].GetProperty("hooks")[0];
			Assert.Equal("agentdotnet", handler.GetProperty("command").GetString());
			string?[] arguments = [.. handler.GetProperty("args").EnumerateArray().Select(static argument => argument.GetString())];
			Assert.Equal(["hook", "stop", "Sample.slnx", "--prefix=gate", "--prefix=--", "--max-parallelism=2"], arguments);
			Assert.DoesNotContain("test", arguments);
		}

		Assert.Empty((await InitAsync(request)).ChangedFiles);

		// Other options replace the hook instead of adding a second one.
		_ = await InitAsync(request with { Settings = new ExecutionSettings() });

		using JsonDocument replaced = JsonDocument.Parse(await ReadAsync(SETTINGS));
		Assert.Equal(2, replaced.RootElement.GetProperty("hooks").GetProperty("Stop").GetArrayLength());
	}

	[Fact]
	public async Task InitAsync_SettingsThatAreNotJson_ChangesNothing()
	{
		_repository.WriteFile("{ // mine\n}\n", ".claude", "settings.json");

		InitReport report = await InitAsync(Request() with { ClaudeHooks = true });

		Assert.Equal(InitOutcome.NotRun, report.Outcome);
		Assert.Equal(PROJECT, await ReadAsync("Lib/Lib.csproj"));
	}

	[Fact]
	public async Task InitAsync_ExistingSkill_IsKeptWithoutForce()
	{
		_repository.WriteFile("mine\n", ".claude", "skills", "agentdotnet", "SKILL.md");
		InitRequest request = Request() with { ClaudeSkill = true };

		InitReport kept = await InitAsync(request);

		_ = Assert.Single(kept.Notes);
		Assert.Equal("mine\n", await ReadAsync(SKILL));

		_ = await InitAsync(request with { Force = true });

		Assert.StartsWith("---\nname: agentdotnet\n", await ReadAsync(SKILL), StringComparison.Ordinal);
		Assert.False(File.Exists(_repository.FullPath(SETTINGS)));
	}

	private static string RemoveAddedGroup(string text)
	{
		int start = text.IndexOf("\r\n\t<ItemGroup>", StringComparison.Ordinal);
		int end = text.IndexOf("</ItemGroup>\r\n", StringComparison.Ordinal) + "</ItemGroup>\r\n".Length;
		return text.Remove(start, end - start);
	}

	private static async Task<InitReport> InitAsync(InitRequest request)
		=> await InitService.InitAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(false);

	private InitRequest Request() => new() { Directory = _repository.Root, Version = "9.9.9", Projects = ["Lib/Lib.csproj"] };

	private Task<string> ReadAsync(string relative) => File.ReadAllTextAsync(_repository.FullPath(relative), TestContext.Current.CancellationToken);
}
