// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Projects;

/// <summary>
/// A small solution in a temporary folder: <c>App</c> references <c>Lib</c>, <c>Tests</c> references <c>App</c>,
/// <c>Other</c> stands alone, and <c>Lib</c> and <c>Other</c> link one shared file.
/// </summary>
internal sealed class SampleSolution : IDisposable
{
	public SampleSolution()
	{
		string folder = Directory.CreateTempSubdirectory("agentdotnet-map-").FullName;
		Root = WorkspacePath.Resolve(folder, folder);

		Write("<Project />", "Directory.Build.props");
		Write("read me", "README.md");
		Write("class Shared { }", "Shared", "Shared.cs");
		WriteProject("Lib", Linked);
		WriteProject("App", Reference("Lib"));
		WriteProject("Tests", Reference("App"));
		WriteProject("Other", Linked);
		foreach (string name in (string[])["Lib", "App", "Tests", "Other"])
		{
			Write($"class {name}Type {{ }}", name, "Code.cs");
		}

		WriteSolution("Lib", "App", "Tests", "Other");
	}

	private static string Linked => """<ItemGroup><Compile Include="../Shared/Shared.cs" /></ItemGroup>""";

	public string Root { get; }

	public string Solution => File("Sample.slnx");

	public static string Reference(string name, string attributes = "")
		=> $"""<ItemGroup><ProjectReference Include="../{name}/{name}.csproj" {attributes} /></ItemGroup>""";

	public string File(params string[] segments) => Path.Join([Root, .. segments]);

	public string Project(string name) => File(name, name + ".csproj");

	public void Write(string content, params string[] segments)
	{
		string path = File(segments);
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		System.IO.File.WriteAllText(path, content);
	}

	public void WriteProject(string name, string body, string frameworks = "<TargetFramework>net10.0</TargetFramework>")
		=> Write($"""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>{frameworks}</PropertyGroup>{body}</Project>""", name, name + ".csproj");

	public void WriteSolution(params string[] names)
		=> Write($"<Solution>{string.Concat(names.Select(static name => $"""<Project Path="{name}/{name}.csproj" />"""))}</Solution>", "Sample.slnx");

	public void Dispose() => Directory.Delete(Root, true);
}
