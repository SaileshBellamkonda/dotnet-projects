// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// Tests for the preview and the application of renames and signature changes.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RefactoringServiceTests : IDisposable
{
	private const string ENGINE = "namespace Lib;\r\n\r\npublic static class Engine\r\n{\r\n\tpublic static void Run(int count, string name) => System.Console.WriteLine(name + count);\r\n}\r\n";

	private const string HOST = "namespace App;\r\n\r\npublic static class Host\r\n{\r\n\tpublic static void Start() => Lib.Engine.Run(1, \"a\");\r\n}\r\n";

	private readonly TemporarySolution _solution = new();

	public void Dispose() => _solution.Dispose();

	[Fact]
	public async Task RenameAsync_Preview_ListsEveryUseAndWritesNothing()
	{
		string solution = await CreateAsync(ENGINE, HOST);

		RefactoringReport report = await RefactoringService.RenameAsync(Rename(solution, "Engine.Run", "Execute"), TestContext.Current.CancellationToken);

		Assert.Equal(RefactoringStatus.Previewed, report.Status);
		Assert.Equal(2, report.Files.Count);
		Assert.False(report.IsComplete);
		Assert.NotEmpty(report.Warnings);
		Assert.Equal(ENGINE, Read("Lib/Engine.cs"));
		Assert.Equal(HOST, Read("App/Host.cs"));
	}

	[Fact]
	public async Task RenameAsync_Apply_LeavesTheSolutionCompiling()
	{
		string solution = await CreateAsync(ENGINE, HOST);

		RefactoringReport report = await RefactoringService.RenameAsync(
			Rename(solution, "Engine.Run", "Execute") with { Apply = true }, TestContext.Current.CancellationToken);

		Assert.Equal(RefactoringStatus.Applied, report.Status);
		Assert.Equal(ENGINE.Replace("Run(", "Execute(", StringComparison.Ordinal), Read("Lib/Engine.cs"));
		Assert.Equal(HOST.Replace("Run(", "Execute(", StringComparison.Ordinal), Read("App/Host.cs"));
		await AssertCompilesAsync(solution);
	}

	[Fact]
	public async Task RenameAsync_ToANameThatClashes_IsRefused()
	{
		string solution = await CreateAsync(ENGINE.Replace("{\r\n\tpublic", "{\r\n\tpublic const int Taken = 1;\r\n\r\n\tpublic", StringComparison.Ordinal), HOST);

		RefactoringReport report = await RefactoringService.RenameAsync(
			Rename(solution, "Engine.Run", "Taken") with { Apply = true }, TestContext.Current.CancellationToken);

		Assert.Equal(RefactoringStatus.Refused, report.Status);
		Assert.Equal(HOST, Read("App/Host.cs"));
	}

	[Fact]
	public async Task RenameAsync_OverrideOfAnOutsideMember_IsRefused()
	{
		string solution = await CreateAsync(
			"namespace Lib;\n\npublic static class Engine\n{\n\tpublic static void Run(int count, string name) { }\n}\n\npublic sealed class Item\n{\n\tpublic override string ToString() => \"\";\n}\n",
			HOST);

		RefactoringReport report = await RefactoringService.RenameAsync(Rename(solution, "Item.ToString", "Text"), TestContext.Current.CancellationToken);

		Assert.Equal(RefactoringStatus.Refused, report.Status);
	}

	[Theory]
	[InlineData("name, count", "Run(string name, int count)", "Run(\"a\", 1)")]
	[InlineData("name", "Run(string name)", "Run(\"a\")")]
	[InlineData("count, name, bool loud = true", "Run(int count, string name, bool loud)", "Run(1, \"a\", true)")]
	public async Task ChangeSignatureAsync_Apply_UpdatesTheCallers(string parameters, string declaration, string call)
	{
		string engine = ENGINE.Replace("name + count", parameters == "name" ? "name" : "name + count", StringComparison.Ordinal);
		string solution = await CreateAsync(engine, HOST);

		RefactoringReport report = await RefactoringService.ChangeSignatureAsync(
			Signature(solution, parameters) with { Apply = true }, TestContext.Current.CancellationToken);

		Assert.Equal(RefactoringStatus.Applied, report.Status);
		Assert.Contains(declaration, Read("Lib/Engine.cs"), StringComparison.Ordinal);
		Assert.Contains(call, Read("App/Host.cs"), StringComparison.Ordinal);
		await AssertCompilesAsync(solution);
	}

	[Fact]
	public async Task ChangeSignatureAsync_Preview_WritesNothing()
	{
		string solution = await CreateAsync(ENGINE, HOST);

		RefactoringReport report = await RefactoringService.ChangeSignatureAsync(Signature(solution, "name, count"), TestContext.Current.CancellationToken);

		Assert.Equal(RefactoringStatus.Previewed, report.Status);
		Assert.Equal(ENGINE, Read("Lib/Engine.cs"));
		Assert.Equal(HOST, Read("App/Host.cs"));
	}

	[Theory]
	[InlineData("public static System.Action<int, string> Get() => Lib.Engine.Run;", "method group")]
	[InlineData("public static System.Linq.Expressions.Expression<System.Action> Get() => () => Lib.Engine.Run(1, \"a\");", "expression tree")]
	public async Task ChangeSignatureAsync_UseItCannotRewrite_SaysWhy(string member, string reason)
	{
		string solution = await CreateAsync(ENGINE, $"namespace App;\n\npublic static class Host\n{{\n\t{member}\n}}\n");

		RefactoringReport report = await RefactoringService.ChangeSignatureAsync(
			Signature(solution, "name, count") with { Apply = true }, TestContext.Current.CancellationToken);

		Assert.Equal(RefactoringStatus.Refused, report.Status);
		Assert.Contains(reason, report.Detail, StringComparison.Ordinal);
		Assert.Equal(ENGINE, Read("Lib/Engine.cs"));
	}

	[Fact]
	public async Task ChangeSignatureAsync_RemovedParameterThatIsUsed_IsRefused()
	{
		string solution = await CreateAsync(ENGINE, HOST);

		RefactoringReport report = await RefactoringService.ChangeSignatureAsync(Signature(solution, "name"), TestContext.Current.CancellationToken);

		Assert.Equal(RefactoringStatus.Refused, report.Status);
		Assert.Contains("'count' is used", report.Detail, StringComparison.Ordinal);
	}

	private async Task<string> CreateAsync(string engine, string host)
	{
		_solution.AddProject("Lib");
		_solution.Write("Lib/Engine.cs", engine);
		_solution.AddProject("App", "<ProjectReference Include=\"../Lib/Lib.csproj\" />");
		_solution.Write("App/Host.cs", host);
		string solution = _solution.AddSolution("Lib", "App");
		await _solution.RestoreAsync(solution, TestContext.Current.CancellationToken).ConfigureAwait(true);
		return solution;
	}

	private RenameRequest Rename(string solution, string name, string newName)
		=> new() { Root = _solution.Root, Solution = solution, Name = name, NewName = newName };

	private SignatureRequest Signature(string solution, string parameters)
		=> new() { Root = _solution.Root, Solution = solution, Name = "Engine.Run", Parameters = parameters };

	private string Read(string file) => File.ReadAllText(Path.Combine(_solution.Root, file));

	private async Task AssertCompilesAsync(string solution)
	{
		using LoadedWorkspace loaded = await new SolutionLoader(_solution.Root).LoadAsync(solution, TestContext.Current.CancellationToken).ConfigureAwait(true);
		foreach (Project project in loaded.Solution.Projects)
		{
			Compilation? compilation = await project.GetCompilationAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
			Assert.DoesNotContain(compilation!.GetDiagnostics(TestContext.Current.CancellationToken), static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		}
	}
}
