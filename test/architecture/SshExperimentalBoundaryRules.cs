// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// The rules that keep draft features of the <c>ssh</c> product behind their experimental marks.
/// </summary>
/// <remarks>
/// <para>
/// A project is experimental when its project file marks the whole assembly; every other project is stable. The rules
/// read syntax and XML only: a type is matched by its simple name.
/// </para>
/// </remarks>
internal static partial class SshExperimentalBoundaryRules
{
	private const string RULE = "experimental-boundary";

	private const string GUIDE = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/";

	/// <summary>The stable projects that hold marked members; every other project of a registry row is marked whole.</summary>
	private static readonly ImmutableHashSet<string> _mixedProjects = ["Ssh.Abstractions", "Ssh.Protocol"];

	/// <summary>
	/// The ids a stable project may suppress: the library itself applies these features or calls their hooks. A new entry
	/// is a decision that no default enables the feature.
	/// </summary>
	private static readonly ImmutableHashSet<(string Project, string Id)> _allowedSuppressions =
	[
		("Ssh.Client", "GBSSH007"),
		("Ssh.Protocol", "GBSSH002"),
		("Ssh.Protocol", "GBSSH010"),
		("Ssh.Server", "GBSSH007"),
		("Ssh.Server", "GBSSH010"),
	];

	/// <summary>One experimental mark.</summary>
	/// <param name="Project">The name of the project that carries it.</param>
	/// <param name="Path">The file that states it.</param>
	/// <param name="Id">The diagnostic id.</param>
	/// <param name="Url">The <c>UrlFormat</c>, or <see langword="null"/>.</param>
	/// <param name="IsAssembly">Whether it marks a whole assembly from a project file.</param>
	internal sealed record Mark(string Project, string Path, string Id, string? Url, bool IsAssembly);

	/// <summary>A project file.</summary>
	/// <param name="Path">The repository-relative path.</param>
	/// <param name="Text">The XML text.</param>
	internal sealed record Project(string Path, string Text)
	{
		/// <summary>Gets the name of the project.</summary>
		public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);
	}

	/// <summary>Finds the project that compiles a file: the one in the nearest folder above it.</summary>
	/// <param name="projects">The projects.</param>
	/// <param name="path">The repository-relative path of the file.</param>
	/// <returns>The project name, or <see langword="null"/>.</returns>
	public static string? Owner(IReadOnlyList<Project> projects, string path) =>
		projects
			.Where(project => path.StartsWith(Folder(project.Path), StringComparison.Ordinal))
			.OrderByDescending(static project => Folder(project.Path).Length)
			.FirstOrDefault()?.Name;

	/// <summary>Reads the <c>GBSSH</c> marks of project files and of code; other products have their own ids.</summary>
	/// <param name="projects">The projects.</param>
	/// <param name="sources">The C# files.</param>
	/// <returns>The marks.</returns>
	public static IReadOnlyList<Mark> ReadMarks(IReadOnlyList<Project> projects, IReadOnlyList<CSharpSourceFile> sources)
	{
		IEnumerable<Mark> assemblies =
			from project in projects
			from item in XDocument.Parse(project.Text).Descendants("AssemblyAttribute")
			where item.Attribute("Include")?.Value.EndsWith("ExperimentalAttribute", StringComparison.Ordinal) == true
			select new Mark(project.Name, project.Path, Metadata(item, "_Parameter1") ?? string.Empty, Metadata(item, "UrlFormat"), true);

		IEnumerable<Mark> members =
			from source in sources
			from attribute in source.Tree.GetRoot().DescendantNodes().OfType<AttributeSyntax>()
			where IsExperimental(attribute)
			let arguments = attribute.ArgumentList?.Arguments ?? default
			select new Mark(
				Owner(projects, source.RelativePath) ?? string.Empty,
				source.RelativePath,
				Literal(arguments.FirstOrDefault(static argument => argument.NameEquals is null)) ?? string.Empty,
				Literal(arguments.FirstOrDefault(static argument => argument.NameEquals?.Name.Identifier.Text == "UrlFormat")),
				false);

		return [.. assemblies.Concat(members).Where(static mark => mark.Id.StartsWith("GBSSH", StringComparison.Ordinal))];
	}

	/// <summary>Finds the references from a stable project to an experimental one. Applications may opt in.</summary>
	/// <param name="projects">The projects.</param>
	/// <param name="marks">The marks.</param>
	/// <returns>One finding per reference.</returns>
	public static IReadOnlyList<SourceViolation> FindStableReferences(IReadOnlyList<Project> projects, IReadOnlyList<Mark> marks)
	{
		ImmutableHashSet<string> experimental = Experimental(marks);

		return
		[
			.. from project in projects
			   where !experimental.Contains(project.Name) && !project.Path.StartsWith("src/apps/", StringComparison.Ordinal)
			   from reference in XDocument.Parse(project.Text).Descendants("ProjectReference")
			   let name = System.IO.Path.GetFileNameWithoutExtension(reference.Attribute("Include")?.Value.Replace('\\', '/') ?? string.Empty)
			   where experimental.Contains(name)
			   select new SourceViolation(project.Path, 0, RULE, $"stable {project.Name} references experimental {name}"),
		];
	}

	/// <summary>
	/// Compares the Projects column of the registry with the marks: every listed project carries its id, on its assembly
	/// unless it is a stable project with marked members or an assembly already marked for another feature, and every mark is
	/// listed.
	/// </summary>
	/// <param name="path">The path of the registry.</param>
	/// <param name="registry">The Markdown text.</param>
	/// <param name="marks">The marks.</param>
	/// <returns>One finding per difference.</returns>
	public static IReadOnlyList<SourceViolation> FindRegistryDrift(string path, string registry, IReadOnlyList<Mark> marks)
	{
		HashSet<(string Id, string Project)> listed =
		[
			.. from row in registry.ReplaceLineEndings("\n").Split('\n')
			   let cells = row.Trim().Trim('|').Split('|')
			   where row.StartsWith('|') && cells.Length > 2 && cells[0].Trim().Trim('`').StartsWith("GBSSH", StringComparison.Ordinal)
			   from Match name in ProjectName().Matches(cells[2])
			   select (cells[0].Trim().Trim('`'), name.Value),
		];

		List<SourceViolation> violations =
		[
			.. from mark in marks
			   where !listed.Contains((mark.Id, mark.Project))
			   select new SourceViolation(mark.Path, 0, RULE, $"{mark.Id} is not listed for {mark.Project} in the registry"),
		];

		foreach ((string id, string project) in listed.Order())
		{
			bool mixed = _mixedProjects.Contains(project) || Experimental(marks).Contains(project);

			if (!marks.Any(mark => mark.Id == id && mark.Project == project && (mixed || mark.IsAssembly)))
			{
				violations.Add(new SourceViolation(path, 0, RULE, $"{project} is listed for {id} but {(mixed ? "marks nothing with it" : "does not mark its assembly with it")}"));
			}
		}

		return violations;
	}

	/// <summary>Finds the ids that link to two pages or to a page the guide does not have.</summary>
	/// <param name="marks">The marks.</param>
	/// <param name="pages">The file names of the SSH guide pages.</param>
	/// <returns>One finding per fault.</returns>
	public static IReadOnlyList<SourceViolation> FindLinkFaults(IReadOnlyList<Mark> marks, ImmutableHashSet<string> pages)
	{
		List<SourceViolation> violations = [];

		foreach (IGrouping<string, Mark> feature in marks.GroupBy(static mark => mark.Id, StringComparer.Ordinal))
		{
			if (feature.Select(static mark => mark.Url).Distinct(StringComparer.Ordinal).Count() > 1)
			{
				violations.Add(new SourceViolation(feature.First().Path, 0, RULE, $"{feature.Key} links to more than one page"));
			}

			foreach (Mark mark in feature)
			{
				string? page = mark.Url?.StartsWith(GUIDE, StringComparison.Ordinal) == true ? mark.Url[GUIDE.Length..] : null;

				if (page is null || !page.EndsWith(".html", StringComparison.Ordinal) || !pages.Contains(page[..^5] + ".md"))
				{
					violations.Add(new SourceViolation(mark.Path, 0, RULE, $"{mark.Id} links to no guide page: '{mark.Url}'"));
				}
			}
		}

		return violations;
	}

	/// <summary>
	/// Finds the public members of stable projects that name an experimental type of a stable project and are not marked
	/// themselves or by a containing type.
	/// </summary>
	/// <param name="sources">The C# files of the stable projects.</param>
	/// <returns>One finding per member.</returns>
	public static IReadOnlyList<SourceViolation> FindUnmarkedSurface(IReadOnlyList<CSharpSourceFile> sources)
	{
		ImmutableHashSet<string> marked =
		[
			.. from source in sources
			   from type in source.Tree.GetRoot().DescendantNodes().OfType<BaseTypeDeclarationSyntax>()
			   where IsMarked(type)
			   select type.Identifier.Text,
		];

		return
		[
			.. from source in sources
			   from member in source.Tree.GetRoot().DescendantNodes().OfType<MemberDeclarationSyntax>()
			   where member is not BaseNamespaceDeclarationSyntax && IsVisible(member) && !IsCovered(member, marked)
			   let exposed = Signature(member)
				   .SelectMany(static node => node.DescendantNodesAndSelf().OfType<SimpleNameSyntax>())
				   .Select(static name => name.Identifier.Text)
				   .FirstOrDefault(marked.Contains)
			   where exposed is not null
			   select new SourceViolation(source.RelativePath, CSharpSourceFile.LineOf(member), RULE, $"a public member exposes {exposed} without an experimental mark"),
		];
	}

	/// <summary>
	/// Finds the blanket suppressions of a C# or build file, and the suppressions of an experimental id that have no
	/// comment, sit above a single project, or are in a stable project that may not suppress it.
	/// </summary>
	/// <param name="path">The repository-relative path.</param>
	/// <param name="text">The text of the file.</param>
	/// <param name="project">The project that compiles the file, or <see langword="null"/>.</param>
	/// <param name="stable">Whether that project is stable.</param>
	/// <returns>One finding per fault.</returns>
	public static IReadOnlyList<SourceViolation> FindSuppressions(string path, string text, string? project, bool stable)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(text);

		string[] lines = text.ReplaceLineEndings("\n").Split('\n');
		bool code = path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);
		List<SourceViolation> violations = [];

		for (int index = 0; index < lines.Length; index++)
		{
			string line = lines[index];

			if ((code ? BlanketPragma() : BlanketProperty()).IsMatch(line))
			{
				violations.Add(new SourceViolation(path, index + 1, RULE, $"blanket warning suppression: {line.Trim()}"));
				continue;
			}

			if (!(code ? PragmaDisable() : NoWarn()).IsMatch(line))
			{
				continue;
			}

			foreach (Match id in SuppressedId().Matches(line))
			{
				string? fault =
					!code && !path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) ? "is suppressed for more than one project"
					: !HasComment(lines, index, code) ? "is suppressed without a comment"
					: stable && !_allowedSuppressions.Contains((project ?? string.Empty, id.Value)) ? $"may not be suppressed in stable {project}"
					: null;

				if (fault is not null)
				{
					violations.Add(new SourceViolation(path, index + 1, RULE, $"{id.Value} {fault}"));
				}
			}
		}

		return violations;
	}

	/// <summary>Gets the names of the projects that mark their assembly.</summary>
	/// <param name="marks">The marks.</param>
	/// <returns>The names.</returns>
	public static ImmutableHashSet<string> Experimental(IReadOnlyList<Mark> marks) =>
		[.. marks.Where(static mark => mark.IsAssembly).Select(static mark => mark.Project)];

	// A comment on the line, or above it past the pragmas and properties of the same group.
	private static bool HasComment(string[] lines, int index, bool code)
	{
		if (code && lines[index].Contains("//", StringComparison.Ordinal))
		{
			return true;
		}

		for (int above = index - 1; above >= 0; above--)
		{
			string line = lines[above].Trim();

			if (code ? line.StartsWith("//", StringComparison.Ordinal) && !line.StartsWith("// ---", StringComparison.Ordinal) : line.EndsWith("-->", StringComparison.Ordinal))
			{
				return true;
			}

			if (line.Length != 0 && !(code ? line.StartsWith("#pragma", StringComparison.Ordinal) : line.StartsWith("<PropertyGroup", StringComparison.Ordinal)))
			{
				return false;
			}
		}

		return false;
	}

	private static string Folder(string project) => project[..(project.LastIndexOf('/') + 1)];

	private static string? Metadata(XElement item, string name) => item.Attribute(name)?.Value ?? item.Element(name)?.Value;

	private static string? Literal(AttributeArgumentSyntax? argument) =>
		argument?.Expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression)
			? literal.Token.ValueText
			: null;

	private static bool IsExperimental(AttributeSyntax attribute) =>
		attribute.Name.ToString().Split('.', ':')[^1] is "Experimental" or "ExperimentalAttribute";

	private static bool IsMarked(MemberDeclarationSyntax member) =>
		member.AttributeLists.SelectMany(static list => list.Attributes).Any(IsExperimental);

	// A partial type may be marked on another of its parts, so containing types are matched by name too.
	private static bool IsCovered(MemberDeclarationSyntax member, ImmutableHashSet<string> marked) =>
		IsMarked(member)
		|| member.AncestorsAndSelf().OfType<BaseTypeDeclarationSyntax>().Any(type => IsMarked(type) || marked.Contains(type.Identifier.Text));

	// Visible outside the assembly: public or protected, in types that are too.
	private static bool IsVisible(MemberDeclarationSyntax member) =>
		member.AncestorsAndSelf().OfType<MemberDeclarationSyntax>()
			.Where(static node => node is not BaseNamespaceDeclarationSyntax)
			.All(static node =>
				node.Modifiers.Any(SyntaxKind.PublicKeyword)
				|| (node.Modifiers.Any(SyntaxKind.ProtectedKeyword) && !node.Modifiers.Any(SyntaxKind.PrivateKeyword))
				|| (node.Parent is InterfaceDeclarationSyntax && !node.Modifiers.Any(SyntaxKind.PrivateKeyword) && !node.Modifiers.Any(SyntaxKind.InternalKeyword)));

	private static IEnumerable<SyntaxNode> Signature(MemberDeclarationSyntax member) => member switch
	{
		MethodDeclarationSyntax method => [method.ReturnType, method.ParameterList, .. method.ConstraintClauses],
		ConstructorDeclarationSyntax constructor => [constructor.ParameterList],
		IndexerDeclarationSyntax indexer => [indexer.Type, indexer.ParameterList],
		BasePropertyDeclarationSyntax property => [property.Type],
		BaseFieldDeclarationSyntax field => [field.Declaration.Type],
		OperatorDeclarationSyntax @operator => [@operator.ReturnType, @operator.ParameterList],
		ConversionOperatorDeclarationSyntax conversion => [conversion.Type, conversion.ParameterList],
		DelegateDeclarationSyntax @delegate => [@delegate.ReturnType, @delegate.ParameterList],
		TypeDeclarationSyntax type => new SyntaxNode?[] { type.BaseList, type.ParameterList }.OfType<SyntaxNode>().Concat(type.ConstraintClauses),
		_ => [],
	};

	[GeneratedRegex(@"Ssh\.[A-Za-z0-9.]*[A-Za-z0-9]", RegexOptions.CultureInvariant)]
	private static partial Regex ProjectName();

	[GeneratedRegex(@"GBSSH\d{3}", RegexOptions.CultureInvariant)]
	private static partial Regex SuppressedId();

	[GeneratedRegex(@"^\s*#pragma\s+warning\s+disable\s*(//.*)?$", RegexOptions.CultureInvariant)]
	private static partial Regex BlanketPragma();

	[GeneratedRegex(@"<(TreatWarningsAsErrors|RunAnalyzers|RunAnalyzersDuringBuild|EnableNETAnalyzers)[^>]*>\s*false\s*<|<WarningLevel[^>]*>\s*0\s*<", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
	private static partial Regex BlanketProperty();

	[GeneratedRegex(@"^\s*#pragma\s+warning\s+disable\b", RegexOptions.CultureInvariant)]
	private static partial Regex PragmaDisable();

	[GeneratedRegex(@"<NoWarn[\s>]", RegexOptions.CultureInvariant)]
	private static partial Regex NoWarn();
}
