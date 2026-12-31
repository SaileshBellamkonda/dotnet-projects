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
	/// <summary>The directives that every probe source starts with.</summary>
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
		// The host sets this value for every framework-dependent application.
		.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
			.Where(path => Path.GetFileName(path).StartsWith("System", StringComparison.Ordinal) || Path.GetFileName(path) is "netstandard.dll" or "mscorlib.dll")
			.Select(path => (MetadataReference)MetadataReference.CreateFromFile(path)),
		MetadataReference.CreateFromFile(typeof(LodeSerializerContext).Assembly.Location),
	];

	/// <summary>Compiles the sources as a library that refers to the framework and Lode.</summary>
	/// <param name="sources">The sources, without the common directives.</param>
	/// <returns>The compilation, before any generator ran.</returns>
	public static CSharpCompilation Compile(params string[] sources)
		=> CSharpCompilation.Create(
			"Probe" + Guid.NewGuid().ToString("N"),
			sources.Select(source => CSharpSyntaxTree.ParseText(USINGS + source, cancellationToken: TestContext.Current.CancellationToken)),
			_references,
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

	/// <summary>Runs the serializer generator over a source.</summary>
	/// <param name="source">The source, without the common directives.</param>
	/// <returns>The compilation with the generated code, and the result of the run.</returns>
	public static (Compilation Output, GeneratorDriverRunResult Result) Run(string source)
	{
		GeneratorDriver driver = CSharpGeneratorDriver.Create(new LodeSerializerGenerator());
		driver = driver.RunGeneratorsAndUpdateCompilation(Compile(source), out Compilation output, out _, TestContext.Current.CancellationToken);
		return (output, driver.GetRunResult());
	}

	/// <summary>Compiles without any warning and returns what <c>Probe.Run()</c> returns.</summary>
	/// <param name="source">The source, without the common directives.</param>
	/// <returns>The text that the probe returns.</returns>
	public static string Execute(string source)
	{
		(Compilation output, GeneratorDriverRunResult result) = Run(source);
		Assert.Empty(result.Diagnostics);
		Assert.Empty(output.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity >= DiagnosticSeverity.Warning));
		using MemoryStream image = new();
		Assert.True(output.Emit(image, cancellationToken: TestContext.Current.CancellationToken).Success);
		image.Position = 0;
		Assembly assembly = new AssemblyLoadContext("probe", isCollectible: true).LoadFromStream(image);
		// The source declares the type and the method, and the method returns a string.
		return (string)assembly.GetType("Probe")!.GetMethod("Run")!.Invoke(null, null)!;
	}

	/// <summary>Gets the registry listing that the generator emits for a source.</summary>
	/// <param name="source">The source, without the common directives.</param>
	/// <returns>The listing lines without their comment marker, each ended by a line feed.</returns>
	public static string Listing(string source)
	{
		(_, GeneratorDriverRunResult result) = Run(source);
		SyntaxTree? tree = result.GeneratedTrees.SingleOrDefault(t => Path.GetFileName(t.FilePath) == "LodeRegistry.g.cs");
		Assert.NotNull(tree);
		SourceText text = tree.GetText(TestContext.Current.CancellationToken);
		return string.Concat(text.Lines.Select(l => l.ToString()).Where(l => l.StartsWith("//|", StringComparison.Ordinal)).Select(l => l[3..] + "\n"));
	}
}
