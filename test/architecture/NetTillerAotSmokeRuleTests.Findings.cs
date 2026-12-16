// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

public partial class NetTillerAotSmokeRuleTests
{
	/// <summary>
	/// Finds the projects that are outside the smoke host by design and that a host reaches all the same, directly or through a project it references.
	/// </summary>
	/// <param name="graph">The project graph that holds the host.</param>
	/// <param name="host">The host project.</param>
	/// <param name="central">The centrally injected items.</param>
	/// <returns>One line for every project outside the host that the host reaches; empty when it reaches none.</returns>
	private static List<string> FindOutsideTheHostViolations(ProjectReferenceGraph graph, ProjectNode host, CentralReferences central)
	{
		HashSet<string> reached = new(NetTillerStandaloneRules.ClosureOf(graph, host, central).Select(static project => project.Name), StringComparer.Ordinal);
		return [.. OutsideTheHost.Where(reached.Contains).Select(name => $"{host.Name} reaches {name}, which is outside the host")];
	}

	/// <summary>
	/// Finds what keeps a project from being what the publish step expects: an executable that is not a test project, published native with fatal and countable warnings, with an expected output.
	/// </summary>
	/// <param name="projectName">The name of the project.</param>
	/// <param name="project">The project file.</param>
	/// <param name="hasExpectedOutput">Whether the expected output file lies in the folder of the project.</param>
	/// <returns>One line per fault; empty when the project is what the publish step expects. A property that is set only in a group with a condition does not count.</returns>
	private static List<string> FindPublishShapeViolations(string projectName, XDocument project, bool hasExpectedOutput)
	{
		Dictionary<string, string> properties = PropertiesOf(project);
		List<string> violations = [];

		if (projectName.EndsWith(".Tests", StringComparison.Ordinal))
		{
			violations.Add($"{projectName} is named as a test project");
		}

		violations.AddRange(RequiredPublishProperties
			.Where(required => !string.Equals(properties.GetValueOrDefault(required.Name), required.Value, StringComparison.Ordinal))
			.Select(required => $"{projectName} does not set {required.Name} to {required.Value} outside a condition"));

		violations.AddRange(NetTillerStandaloneRules.ParseManifest(project).PackageReferences
			.Where(static package => package.StartsWith("xunit", StringComparison.OrdinalIgnoreCase))
			.Select(package => $"{projectName} references the test package {package}"));

		if (!hasExpectedOutput)
		{
			violations.Add($"{projectName} has no expected-output.txt");
		}

		return violations;
	}

	/// <summary>
	/// Finds what keeps the vendor driver projects from reaching a host through the umbrella package alone.
	/// </summary>
	/// <param name="graph">The project graph that holds the host.</param>
	/// <param name="host">The host project.</param>
	/// <param name="central">The centrally injected items.</param>
	/// <param name="vendors">The names of the vendor driver projects.</param>
	/// <returns>One line for every vendor project the host references itself, one when the host does not reference the umbrella and one for every vendor project outside the closure of the host; empty when the vendors reach the host through the umbrella alone.</returns>
	private static List<string> FindVendorReachViolations(ProjectReferenceGraph graph, ProjectNode host, CentralReferences central, IReadOnlyCollection<string> vendors)
	{
		HashSet<string> reached = new(NetTillerStandaloneRules.ClosureOf(graph, host, central).Select(static project => project.Name), StringComparer.Ordinal);
		string[] direct = [.. host.References.Select(static edge => edge.Name)];

		List<string> violations = [.. direct.Where(name => vendors.Contains(name, StringComparer.Ordinal)).Select(name => $"{host.Name} references the vendor project {name} itself")];

		if (!direct.Contains(VendorDriverRules.UMBRELLA_NAME, StringComparer.Ordinal))
		{
			violations.Add($"{host.Name} does not reference {VendorDriverRules.UMBRELLA_NAME}");
		}

		violations.AddRange(vendors.Where(vendor => !reached.Contains(vendor)).Select(vendor => $"{host.Name} does not reach {vendor} through {VendorDriverRules.UMBRELLA_NAME}"));
		return violations;
	}

	/// <summary>
	/// Names the verbs of the vendor driver projects: the public extension methods of the public static classes in the files below a vendor folder (<c>src/nettiller/Drivers/&lt;Vendor&gt;</c>); the files that lie directly in the folder of the drivers are the umbrella's.
	/// </summary>
	/// <param name="driverSources">The parsed sources of the folder of the drivers.</param>
	/// <returns>The method names in ordinal order, each once.</returns>
	private static IReadOnlyList<string> FindVendorVerbNames(IEnumerable<CSharpSourceFile> driverSources) =>
	[
		.. driverSources
			.Where(static file => file.RelativePath.StartsWith("src/nettiller/Drivers/", StringComparison.Ordinal) && file.RelativePath.IndexOf('/', "src/nettiller/Drivers/".Length) >= 0)
			.SelectMany(static file => file.Tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>())
			.Where(static type => Has(type.Modifiers, SyntaxKind.PublicKeyword) && Has(type.Modifiers, SyntaxKind.StaticKeyword))
			.SelectMany(static type => type.Members.OfType<MethodDeclarationSyntax>())
			.Where(static method => Has(method.Modifiers, SyntaxKind.PublicKeyword) && method.ParameterList.Parameters.Count > 0 && Has(method.ParameterList.Parameters[0].Modifiers, SyntaxKind.ThisKeyword))
			.Select(static method => method.Identifier.ValueText)
			.Distinct(StringComparer.Ordinal)
			.Order(StringComparer.Ordinal),
	];

	/// <summary>
	/// Finds the calls of the vendor verbs in the sources of the host. A name counts when it stands alone as an identifier and is followed by an argument list or a type argument list, in code only (not in a comment or a string).
	/// </summary>
	/// <param name="hostSources">The parsed sources of the host.</param>
	/// <param name="vendorVerbs">The names of the vendor verbs, from <see cref="FindVendorVerbNames"/>.</param>
	/// <returns>One finding per call, with its file and line; empty when there is none or when no verb is given.</returns>
	private static IReadOnlyList<SourceViolation> FindVendorVerbCalls(IEnumerable<CSharpSourceFile> hostSources, IReadOnlyCollection<string> vendorVerbs)
	{
		if (vendorVerbs.Count == 0)
		{
			return [];
		}

		BannedPattern call = new(
			"vendor-verb",
			new Regex($@"\b(?:{string.Join('|', vendorVerbs.Select(Regex.Escape))})\s*[(<]", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)),
			"the host reaches the vendor drivers through the verbs of the umbrella package alone");

		return [.. hostSources.SelectMany(file => SourcePatternRules.Scan(file, [call], "smoke host"))];
	}

	private static bool Has(SyntaxTokenList modifiers, SyntaxKind kind) => modifiers.Any(modifier => modifier.IsKind(kind));

	private static List<CSharpSourceFile> LoadSources(string repositoryRoot, string folder) =>
	[
		.. RepositoryFiles.Enumerate(repositoryRoot, folder)
			.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
			.Select(path => CSharpSourceFile.Load(repositoryRoot, path)),
	];

	private static List<string> FindReach(ProjectNode host, IEnumerable<ProjectNode> libraries, string[] vendors) =>
		FindVendorReachViolations(ProjectReferenceGraph.Create("/synthetic", [host, .. libraries]), host, CentralReferences.None, vendors);

	private static List<string> FindOutside(ProjectNode host, IEnumerable<ProjectNode> libraries) =>
		FindOutsideTheHostViolations(ProjectReferenceGraph.Create("/synthetic", [host, .. libraries]), host, CentralReferences.None);

	private static ProjectNode Library(string name, params IEnumerable<string> references) =>
		new(
			name,
			$"src/synthetic/{name}/{name}.csproj",
			ProjectTier.Library,
			null,
			[.. references.Select(static reference => new ProjectEdge(reference, $"/synthetic/{reference}/{reference}.csproj"))]);

	private static Dictionary<string, string> PropertiesOf(XDocument project) =>
		project.Descendants("PropertyGroup")
			.Where(static group => group.Attribute("Condition") is null)
			.SelectMany(static group => group.Elements())
			.GroupBy(static element => element.Name.LocalName, StringComparer.Ordinal)
			.ToDictionary(static group => group.Key, static group => group.Last().Value.Trim(), StringComparer.Ordinal);

	private static ProjectNode Node(params string[] references) =>
		new(
			SMOKE_PROJECT_NAME,
			"test/synthetic/AotSmoke.csproj",
			ProjectTier.Library,
			null,
			[.. references.Select(static reference => new ProjectEdge(reference, $"/synthetic/{reference}/{reference}.csproj"))]);
}
