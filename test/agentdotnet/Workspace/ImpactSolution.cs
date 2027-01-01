// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// One loaded solution for the impact tests: <c>Lib</c>, used by <c>Middle</c> and <c>App</c>; <c>MiddleTests</c> reaches
/// <c>Lib</c> only through <c>Middle</c>, and <c>OtherTests</c> reaches nothing.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "A class fixture of a public test class is public.")]
public sealed class ImpactSolution : IAsyncLifetime
{
	private readonly TemporarySolution _solution = new();

	private LoadedWorkspace? _loaded;

	internal ImpactAnalyzer Analyzer { get; private set; } = null!;

	internal string ProjectPath(string name) => Path.Combine(_solution.Root, name, name + ".csproj");

	public async ValueTask InitializeAsync()
	{
		_solution.AddProject("Lib");
		_solution.Write(
			"Lib/Engine.cs",
			"namespace Lib;\n\npublic static class Engine\n{\n\tpublic const int LIMIT = 3;\n\n\tpublic static void Run() { }\n}\n");
		_solution.AddProject("Middle", "<ProjectReference Include=\"../Lib/Lib.csproj\" />");
		_solution.Write(
			"Middle/Facade.cs",
			"namespace Middle;\n\npublic static class Facade\n{\n\tpublic static void Start() => Lib.Engine.Run();\n}\n");
		_solution.AddProject("App", "<ProjectReference Include=\"../Lib/Lib.csproj\" />");
		_solution.Write(
			"App/Host.cs",
			"namespace App;\n\npublic static class Host\n{\n\tpublic static readonly int Limit = Lib.Engine.LIMIT;\n}\n");
		_solution.AddProject(
			"MiddleTests",
			"<ProjectReference Include=\"../Middle/Middle.csproj\" />",
			properties: "<IsTestProject>true</IsTestProject>");
		_solution.AddProject("OtherTests", properties: "<IsTestingPlatformApplication>true</IsTestingPlatformApplication>");

		string path = _solution.AddSolution("Lib", "Middle", "App", "MiddleTests", "OtherTests");
		await _solution.RestoreAsync(path, CancellationToken.None).ConfigureAwait(true);
		_loaded = await new SolutionLoader(_solution.Root).LoadAsync(path).ConfigureAwait(true);
		Analyzer = new ImpactAnalyzer(_loaded);
	}

	public ValueTask DisposeAsync()
	{
		_loaded?.Dispose();
		_solution.Dispose();
		return ValueTask.CompletedTask;
	}
}
