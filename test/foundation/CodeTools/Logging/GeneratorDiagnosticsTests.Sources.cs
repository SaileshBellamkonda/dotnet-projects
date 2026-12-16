// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace GoldBull.CodeTools.Logging;

public sealed partial class GeneratorDiagnosticsTests
{
	private static bool WithoutLoggingAssemblies(string name)
		=> !name.StartsWith("Microsoft.Extensions.Logging", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("GoldBull.Logging", StringComparison.OrdinalIgnoreCase);

	private static DiagnosticCase Case(string id)
		=> _cases.Value.TryGetValue(id, out DiagnosticCase? found) ? found : throw new KeyNotFoundException("The diagnostic table has no row for " + id + ".");

	private static List<DiagnosticDescriptor> Descriptors()
		=> [.. typeof(DiagnosticDescriptors)
			.GetFields(BindingFlags.Public | BindingFlags.Static)
			.Where(field => field.FieldType == typeof(DiagnosticDescriptor))
			.Select(field => (DiagnosticDescriptor)field.GetValue(null)!)
			.OrderBy(descriptor => descriptor.Id, StringComparer.Ordinal)];

	private static TheoryData<string> ToTheoryData(IEnumerable<string> ids)
	{
		TheoryData<string> data = [];

		foreach (string id in ids)
		{
			data.Add(id);
		}

		return data;
	}

	private static TheoryData<string> ToTheoryData(params string[] ids) => ToTheoryData((IEnumerable<string>)ids);

	private static List<string> LocationProblems(Diagnostic diagnostic, GeneratorRun run, DiagnosticCase diagnosticCase, Scenario scenario)
	{
		List<string> problems = [];

		if (diagnosticCase.InTranslationFile)
		{
			FileLinePositionSpan span = diagnostic.Location.GetLineSpan();

			if (diagnostic.Location.Kind != LocationKind.ExternalFile)
			{
				problems.Add("is located as " + diagnostic.Location.Kind + " instead of in a translation file");
			}

			if (!scenario.Files.Any(file => file.Path == span.Path))
			{
				problems.Add("points at " + span.Path + ", which is none of the translation files");
			}

			return problems;
		}

		if (!diagnostic.Location.IsInSource)
		{
			problems.Add("is located as " + diagnostic.Location.Kind + " instead of in C# source");
		}
		else if (diagnostic.Location.SourceTree!.FilePath != SOURCE_PATH)
		{
			problems.Add("points at " + diagnostic.Location.SourceTree.FilePath + " instead of " + SOURCE_PATH);
		}
		else if (!run.InputCompilation.SyntaxTrees.Any(tree => ReferenceEquals(tree, diagnostic.Location.SourceTree)))
		{
			problems.Add("points into a syntax tree that is not part of the compilation");
		}

		return problems;
	}

	private static List<ReleaseRow> ReadReleaseRows()
	{
		string root = AppContext.BaseDirectory;

		while (!File.Exists(Path.Combine(root, "dotnet-projects.slnx")))
		{
			DirectoryInfo? parent = Directory.GetParent(root);
			Assert.NotNull(parent);
			root = parent.FullName;
		}

		List<ReleaseRow> rows = [];

		foreach (string line in File.ReadAllLines(Path.Combine(root, RELEASES_FILE)))
		{
			string[] cells = [.. line.Split('|').Select(cell => cell.Trim())];

			if (cells.Length == 4 && cells[0].StartsWith("GBLOG", StringComparison.Ordinal))
			{
				rows.Add(new ReleaseRow(cells[0], cells[1], cells[2], cells[3]));
			}
		}

		return rows;
	}

	private static string Class(string members) => LogSource.StaticClass(members);

	private static string Hello(string signature) => Class(ATTR + "\npublic static partial void Hello(" + signature + ");");

	/// <summary>A culture file with one entry, by default the translation of <c>Log.Hello</c>.</summary>
	private static TranslationFileSpec CultureFile(string path, bool unverified, string key = "Log.Hello", string culture = "de")
		=> new(path, culture, null, unverified, new EquatableArray<TranslationEntry>(new List<TranslationEntry> { TranslationEntry.Create(key, "Hallo.", null) }), null);

	/// <summary>A file without a culture that defines each key with the text <c>Text.</c>.</summary>
	private static TranslationFileSpec NeutralFile(string path, params string[] keys)
		=> new(path, null, null, false, new EquatableArray<TranslationEntry>(keys.Select(key => TranslationEntry.Create(key, "Text.", new LocationInfo(path, default, default))).ToList()), null);

	/// <summary>A minimal, valid method with the given resource key and a message without placeholders.</summary>
	private static LogMethodSpec MethodWithKey(string resourceKey)
	{
		_ = MessageTemplate.TryParse("Hello.", out MessageTemplate template, out _);

		return new LogMethodSpec(
			new ContainerSpec("N", new EquatableArray<TypeNode>(new List<TypeNode> { new("class", "Log") }), "N.Log"),
			"Hello",
			"public static partial",
			false,
			"logger",
			null,
			2,
			null,
			1,
			false,
			null,
			false,
			"Hello.",
			false,
			template,
			resourceKey,
			null,
			null,
			EquatableArray<LogParameterSpec>.Empty,
			null,
			null,
			false);
	}

	private static string PendingHello(string signature) => Class(PENDING_ATTR + "\npublic static partial void Hello(" + signature + ");");

	private static string Service(string members) => LogSource.Wrap(ServiceBody(members));

	private static string ClassBody(string members) => "public static partial class Log\n{\n" + members + "\n}";

	private static string ServiceBody(string members) => "public sealed partial class Service\n{\n" + members + "\n}";

	private static string WithAttributes(string body) => LogSource.WithClassification(body);

	private static Scenario Cs(string source, params (string Path, string Text)[] files) => new([(SOURCE_PATH, source)], files);

	private static string Hello(string attribute, string signature) => Class(attribute + "\npublic static partial void Hello(" + signature + ");");
}
