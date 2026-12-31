// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.Lode.Generators;

/// <summary>
/// Tests of the registry-file check of the build, which drive <c>dotnet build</c> on a project outside the repository.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RegistryFileCheckTests : IDisposable
{
	private const string REGISTRY = "%lode 1\n\n\"Probe.Shape\" {\n  tags {\n    \"Circle\" {\n      type: \"Probe.Circle\"\n      payload: \"record\"\n    }\n  }\n}\n";

	private const string SHAPE = """
		using GoldBull.Lode.Serialization.Attributes;

		namespace Probe;

		[LodePolymorphic]
		[LodeDerivedType(typeof(Circle), "Circle")]
		public abstract record Shape;

		public sealed record Circle(double R) : Shape;
		""";

	private readonly string _folder = Directory.CreateTempSubdirectory("lode-registry-").FullName;

	private string? _workingFolder;

	private string RegistryFile => Path.Combine(_folder, "LodeRegistry.lode");

	/// <inheritdoc/>
	public void Dispose()
		=> Directory.Delete(_folder, recursive: true);

	/// <summary>A matching file, with either line ending, lets the build succeed and stays as it is.</summary>
	/// <param name="ending">The line ending of the file.</param>
	[Theory]
	[Trait("Case", "TC-GEN-011")]
	[InlineData("\n")]
	[InlineData("\r\n")]
	public async Task MatchingFile_ShouldBuild(string ending)
	{
		string committed = REGISTRY.ReplaceLineEndings(ending);
		await WriteProjectAsync(SHAPE);
		await File.WriteAllTextAsync(RegistryFile, committed, TestContext.Current.CancellationToken);

		(int exit, string log) = await BuildAsync();

		AssertSucceeded(exit, log);
		Assert.Equal(committed, await File.ReadAllTextAsync(RegistryFile, TestContext.Current.CancellationToken));
	}

	/// <summary>A stale or missing file fails the build and names the file.</summary>
	[Fact]
	[Trait("Case", "TC-GEN-012")]
	public async Task StaleOrMissingFile_ShouldFailTheBuild()
	{
		await WriteProjectAsync(SHAPE);
		await File.WriteAllTextAsync(RegistryFile, REGISTRY.Replace("  tags {", "  default: \"Circle\"\n  tags {", StringComparison.Ordinal), TestContext.Current.CancellationToken);

		(int stale, string staleLog) = await BuildAsync();
		File.Delete(RegistryFile);
		(int missing, string missingLog) = await BuildAsync();

		Assert.NotEqual(0, stale);
		Assert.Contains("GBLD0703", staleLog, StringComparison.Ordinal);
		Assert.Contains("LodeRegistry.lode", staleLog, StringComparison.Ordinal);
		Assert.NotEqual(0, missing);
		Assert.Contains("GBLD0703", missingLog, StringComparison.Ordinal);
	}

	/// <summary>A file without any registry fails the build; a project without both builds and gets no file.</summary>
	[Fact]
	[Trait("Case", "TC-GEN-013")]
	public async Task FileWithoutARegistry_ShouldFailTheBuild()
	{
		await WriteProjectAsync("namespace Probe; public sealed record Plain(int X);");
		await File.WriteAllTextAsync(RegistryFile, REGISTRY, TestContext.Current.CancellationToken);

		(int extra, string log) = await BuildAsync();
		File.Delete(RegistryFile);
		(int without, string withoutLog) = await BuildAsync();

		Assert.NotEqual(0, extra);
		Assert.Contains("GBLD0703", log, StringComparison.Ordinal);
		Assert.Contains("LodeRegistry.lode", log, StringComparison.Ordinal);
		AssertSucceeded(without, withoutLog);
		Assert.False(File.Exists(RegistryFile));
	}

	/// <summary>The update property writes the listing, after which the build succeeds without it.</summary>
	[Fact]
	[Trait("Case", "TC-GEN-014")]
	public async Task UpdateProperty_ShouldWriteTheFile()
	{
		await WriteProjectAsync(SHAPE);

		(int update, string log) = await BuildAsync("-p:LodeUpdateRegistry=true");
		(int after, string afterLog) = await BuildAsync();

		AssertSucceeded(update, log);
		Assert.Equal(REGISTRY, await File.ReadAllTextAsync(RegistryFile, TestContext.Current.CancellationToken));
		AssertSucceeded(after, afterLog);
	}

	/// <summary>The check works when the build is started from another folder.</summary>
	[Fact]
	[Trait("Case", "TC-GEN-012")]
	public async Task BuildFromAnotherFolder_ShouldStillCheckTheFile()
	{
		await WriteProjectAsync(SHAPE);
		await File.WriteAllTextAsync(RegistryFile, REGISTRY, TestContext.Current.CancellationToken);
		_workingFolder = Path.GetTempPath();

		(int exit, string log) = await BuildAsync(Path.Combine(_folder, "Probe.csproj"));

		AssertSucceeded(exit, log);
	}

	private static string RepositoryRoot()
	{
		string? folder = AppContext.BaseDirectory;
		while (folder is not null && !File.Exists(Path.Combine(folder, "src", "foundation", "Lode", "Generators", "build", "Project.targets")))
		{
			folder = Path.GetDirectoryName(folder);
		}

		Assert.NotNull(folder);
		return folder;
	}

	private async Task WriteProjectAsync(string source)
	{
		string targets = Path.Combine(RepositoryRoot(), "src", "foundation", "Lode", "Generators", "build", "Project.targets");
		string project = $"""
			<Project Sdk="Microsoft.NET.Sdk">
				<PropertyGroup>
					<TargetFramework>net10.0</TargetFramework>
				</PropertyGroup>
				<ItemGroup>
					<Analyzer Include="{typeof(LodeSerializerGenerator).Assembly.Location}" />
					<Reference Include="{typeof(Serialization.LodeSerializerContext).Assembly.Location}" />
				</ItemGroup>
				<Import Project="{targets}" />
			</Project>
			""";
		await File.WriteAllTextAsync(Path.Combine(_folder, "Probe.csproj"), project, TestContext.Current.CancellationToken).ConfigureAwait(false);
		await File.WriteAllTextAsync(Path.Combine(_folder, "Probe.cs"), source, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private async Task<(int Exit, string Log)> BuildAsync(params string[] arguments)
	{
		ProcessStartInfo start = new("dotnet", ["build", "-nodeReuse:false", "-p:UseSharedCompilation=false", .. arguments])
		{
			WorkingDirectory = _workingFolder ?? _folder,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};

		// The test runner's MSBuild settings belong to this repository, not to the project under test.
		foreach (string name in start.Environment.Keys.Where(k => k.StartsWith("MSBuild", StringComparison.OrdinalIgnoreCase)).ToList())
		{
			start.Environment.Remove(name);
		}

		// Null only when an existing process is reused, which a new start without the shell never does.
		using Process process = Process.Start(start)!;
		Task<string> errors = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
		string output = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		await process.WaitForExitAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		return (process.ExitCode, output + await errors.ConfigureAwait(false));
	}

	// Fails with the log of a build that did not succeed.
	private static void AssertSucceeded(int exitCode, string log)
	{
		if (exitCode != 0)
		{
			Assert.Fail(log);
		}
	}
}
