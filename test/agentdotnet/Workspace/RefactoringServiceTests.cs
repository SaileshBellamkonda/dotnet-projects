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

	[Theory]
	[InlineData("public static class Ext { public static void Run(this Box box, string name) { } }", "new Box().Run(\"a\")")]
	[InlineData("public class Small : Box { public void Run(object name) { } }", "new Small().Run(\"a\", 1)")]
	[InlineData("public static class Ext { public static void Run(this Box box, string name) { } public static System.Action<string> Get() => new Box().Run; }", "Ext.Get()")]
	public async Task ChangeSignatureAsync_AnotherMethodThatWouldBeShadowed_IsRefused(string other, string use)
	{
		string engine = $"namespace Lib;\n\npublic class Box\n{{\n\tpublic void Run(string name, int count) {{ }}\n}}\n\n{other}\n";
		string solution = await CreateAsync(engine, $"namespace App;\n\nusing Lib;\n\npublic static class Host\n{{\n\tpublic static void Start() => {use};\n}}\n");

		RefactoringReport report = await RefactoringService.ChangeSignatureAsync(
			Signature(solution, "name") with { Name = "Box.Run", Apply = true }, TestContext.Current.CancellationToken);

		Assert.Equal(RefactoringStatus.Refused, report.Status);
		Assert.Contains("would then call", report.Detail, StringComparison.Ordinal);
		Assert.Equal(engine, Read("Lib/Engine.cs"));
	}

	[Theory]
	[InlineData("reader.Next")]
	[InlineData("items[0]")]
	[InlineData("(int)boxed")]
	[InlineData("reader + 1")]
	[InlineData("(Reader)1")]
	public async Task ChangeSignatureAsync_RemovedArgumentThatCanDoSomething_IsRefused(string argument)
	{
		string engine = ENGINE.Replace("name + count", "name", StringComparison.Ordinal);
		string host = "namespace App;\n\npublic class Reader\n{\n\tpublic int Next => 1;\n\tpublic static int operator +(Reader reader, int more) => more;\n"
			+ "\tpublic static explicit operator Reader(int value) => new();\n\tpublic static implicit operator int(Reader reader) => 1;\n}\n\n"
			+ $"public static class Host\n{{\n\tpublic static void Start(Reader reader, int[] items, object boxed) => Lib.Engine.Run({argument}, \"a\");\n}}\n";
		string solution = await CreateAsync(engine, host);

		RefactoringReport report = await RefactoringService.ChangeSignatureAsync(Signature(solution, "name"), TestContext.Current.CancellationToken);

		Assert.Equal(RefactoringStatus.Refused, report.Status);
		Assert.Contains("does something when it is evaluated", report.Detail, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ChangeSignatureAsync_RemovedArgumentThatOnlyReads_IsDropped()
	{
		string engine = ENGINE.Replace("name + count", "name", StringComparison.Ordinal);
		string solution = await CreateAsync(engine, "namespace App;\n\npublic static class Host\n{\n\tpublic static void Start(int a, long b) => Lib.Engine.Run(-a + (int)b + int.MaxValue, \"a\");\n}\n");

		RefactoringReport report = await RefactoringService.ChangeSignatureAsync(
			Signature(solution, "name") with { Apply = true }, TestContext.Current.CancellationToken);

		Assert.Equal(RefactoringStatus.Applied, report.Status);
		Assert.Contains("Run(\"a\")", Read("App/Host.cs"), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Lib/Engine.Designer.cs", "")]
	[InlineData("Lib/Engine.g.cs", "")]
	[InlineData("Lib/Engine.cs", "// <auto-generated/>\r\n")]
	public async Task ChangeSignatureAsync_CheckedInGeneratedFile_IsRefused(string file, string header)
	{
		_solution.AddProject("Lib");
		_solution.Write(file, header + ENGINE);
		string solution = _solution.AddSolution("Lib");
		await _solution.RestoreAsync(solution, TestContext.Current.CancellationToken);

		RefactoringReport report = await RefactoringService.ChangeSignatureAsync(
			Signature(solution, "name, count") with { Apply = true }, TestContext.Current.CancellationToken);

		Assert.Equal(RefactoringStatus.Refused, report.Status);
		Assert.Contains("generated file", report.Detail, StringComparison.Ordinal);
		Assert.Equal(header + ENGINE, Read(file));
	}

	[Fact]
	public async Task ChangeSignatureAsync_FileThatCannotBeWritten_LeavesEveryFile()
	{
		string solution = await CreateAsync(ENGINE, HOST);
		string locked = Path.Combine(_solution.Root, "Lib", "Engine.cs");
		File.SetAttributes(locked, FileAttributes.ReadOnly);

		try
		{
			RefactoringReport report = await RefactoringService.ChangeSignatureAsync(
				Signature(solution, "name, count") with { Apply = true }, TestContext.Current.CancellationToken);

			Assert.Equal(RefactoringStatus.Refused, report.Status);
			Assert.Contains("cannot be written", report.Detail, StringComparison.Ordinal);
			Assert.Equal(HOST, Read("App/Host.cs"));
		}
		finally
		{
			File.SetAttributes(locked, FileAttributes.Normal);
		}
	}

	[Fact]
	public async Task RenameAsync_BuildFileWrittenWhileLoading_ListsEveryUseAlsoTheFirstTime()
	{
		// The target writes the global using that Host needs, after the project that imports the file is evaluated.
		_solution.Write(
			"Directory.Build.props",
			"<Project><Import Project=\"$(MSBuildProjectDirectory)/obj/Late.g.props\" Condition=\"Exists('$(MSBuildProjectDirectory)/obj/Late.g.props')\" /></Project>");
		_solution.Write(
			"Directory.Build.targets",
			"<Project><Target Name=\"WriteLate\" BeforeTargets=\"PrepareForBuild\" Condition=\"'$(MSBuildProjectName)' == 'App'\">"
			+ "<WriteLinesToFile File=\"$(MSBuildProjectDirectory)/obj/Late.g.props\" Overwrite=\"true\" WriteOnlyWhenDifferent=\"true\" "
			+ "Lines=\"&lt;Project&gt;&lt;ItemGroup&gt;&lt;Using Include=&quot;Lib&quot; /&gt;&lt;/ItemGroup&gt;&lt;/Project&gt;\" /></Target></Project>");
		_solution.AddProject("Gen");
		_solution.AddProject("Lib");
		_solution.Write("Lib/Engine.cs", ENGINE);
		_solution.AddProject(
			"App",
			"<ProjectReference Include=\"../Lib/Lib.csproj\" /><ProjectReference Include=\"../Gen/Gen.csproj\" OutputItemType=\"Analyzer\" ReferenceOutputAssembly=\"false\" />");
		_solution.Write("App/Host.cs", HOST.Replace("Lib.Engine", "Engine", StringComparison.Ordinal));
		string solution = _solution.AddSolution("Gen", "Lib", "App");
		await _solution.RestoreAsync(solution, TestContext.Current.CancellationToken).ConfigureAwait(true);

		RefactoringReport first = await RefactoringService.RenameAsync(Rename(solution, "Engine.Run", "Execute"), TestContext.Current.CancellationToken);
		RefactoringReport second = await RefactoringService.RenameAsync(Rename(solution, "Engine.Run", "Execute"), TestContext.Current.CancellationToken);

		Assert.Equal(2, first.Files.Count);
		Assert.Equal(first.PreviewId, second.PreviewId);
		Assert.False(first.IsComplete);
		Assert.Contains("dotnet build \"Gen/Gen.csproj\" -c Debug", first.Detail, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RenameAsync_NotRestored_SaysHowToRestore()
	{
		_solution.AddProject("Lib");
		_solution.Write("Lib/Engine.cs", ENGINE);
		string solution = _solution.AddSolution("Lib");

		RefactoringReport report = await RefactoringService.RenameAsync(Rename(solution, "Engine.Run", "Execute"), TestContext.Current.CancellationToken);

		Assert.False(report.IsComplete);
		Assert.Contains("dotnet restore \"All.slnx\"", report.Detail, StringComparison.Ordinal);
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
