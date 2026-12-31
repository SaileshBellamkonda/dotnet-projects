// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.Loader;

using Microsoft.CodeAnalysis.Text;

namespace GoldBull.Lode.Generators;

/// <summary>
/// Compiles sources with the generator, and runs a probe in the result.
/// </summary>
internal static class GeneratorHarness
{
	public const string USINGS = """
		#nullable enable
		using System;
		using System.Collections.Generic;
		using System.Text;
		using GoldBull.Lode.Serialization;
		using GoldBull.Lode.Serialization.Attributes;

		""";

	private static readonly ImmutableArray<MetadataReference> _references =
	[
		.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
			.Where(path => Path.GetFileName(path).StartsWith("System", StringComparison.Ordinal) || Path.GetFileName(path) is "netstandard.dll" or "mscorlib.dll")
			.Select(path => (MetadataReference)MetadataReference.CreateFromFile(path)),
		MetadataReference.CreateFromFile(typeof(LodeSerializerContext).Assembly.Location),
	];

	public static CSharpCompilation Compile(params string[] sources)
		=> CSharpCompilation.Create(
			"Probe" + Guid.NewGuid().ToString("N"),
			sources.Select(source => CSharpSyntaxTree.ParseText(USINGS + source, cancellationToken: TestContext.Current.CancellationToken)),
			_references,
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

	public static (Compilation Output, GeneratorDriverRunResult Result) Run(string source)
	{
		GeneratorDriver driver = CSharpGeneratorDriver.Create(new LodeSerializerGenerator());
		driver = driver.RunGeneratorsAndUpdateCompilation(Compile(source), out Compilation output, out _, TestContext.Current.CancellationToken);
		return (output, driver.GetRunResult());
	}

	/// <summary>Compiles without any warning and returns what <c>Probe.Run()</c> returns.</summary>
	public static string Execute(string source)
	{
		(Compilation output, GeneratorDriverRunResult result) = Run(source);
		Assert.Empty(result.Diagnostics);
		Assert.Empty(output.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity >= DiagnosticSeverity.Warning));
		using MemoryStream image = new();
		Assert.True(output.Emit(image, cancellationToken: TestContext.Current.CancellationToken).Success);
		image.Position = 0;
		Assembly assembly = new AssemblyLoadContext("probe", isCollectible: true).LoadFromStream(image);
		return (string)assembly.GetType("Probe")!.GetMethod("Run")!.Invoke(null, null)!;
	}

	public static string Listing(string source)
	{
		(_, GeneratorDriverRunResult result) = Run(source);
		SyntaxTree? tree = result.GeneratedTrees.SingleOrDefault(t => Path.GetFileName(t.FilePath) == "LodeRegistry.g.cs");
		Assert.NotNull(tree);
		SourceText text = tree.GetText(TestContext.Current.CancellationToken);
		return string.Concat(text.Lines.Select(l => l.ToString()).Where(l => l.StartsWith("//|", StringComparison.Ordinal)).Select(l => l[3..] + "\n"));
	}
}
