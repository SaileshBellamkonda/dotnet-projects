// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Enforces the "no reflection" rule of the AOT-first NetTiller libraries and the text-extraction engine. See
/// <see cref="ReflectionRules"/> for the exact list of banned constructs, the scope and the allow-list.
/// </summary>
/// <remarks>
/// <para>
/// The scope is every file below <c>src/nettiller/Core</c>, <c>src/nettiller/Governance/Approval</c>, <c>src/nettiller/Governance/AuditChain</c>, <c>src/nettiller/Governance/DenyLists</c>, <c>src/nettiller/Governance/PolicyEngine</c>, <c>src/nettiller/Health</c>, <c>src/nettiller/Inventory</c>, <c>src/nettiller/Leasing</c>, <c>src/nettiller/Management</c>, <c>src/nettiller/Profiles</c>, <c>src/nettiller/Protocol</c>, <c>src/nettiller/Resilience</c> and <c>src/nettiller/Testing</c>, plus <c>src/foundation/TextExtract</c> and
/// <c>src/foundation/Lode</c> (without its generator, schema, web and HTTP projects) once those folders exist, except the files below a folder that holds the project of an engine-facing layer of a pack (a project with a <c>Workflow</c> or <c>DTFx</c> name segment). The template-parsing projects are not scanned. The controls below feed samples to the same rule
/// function, so a pattern that stopped matching turns the suite red.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public partial class ReflectionScanTests
{
	/// <summary>
	/// The path that the samples of the controls claim to have; it lies in a scanned folder.
	/// </summary>
	private const string SAMPLE_PATH = "src/nettiller/Core/Sessions/Sample.cs";

	/// <summary>
	/// Verifies that no NetTiller source file and no project-level using in the scanned folders uses reflection.
	/// </summary>
	[Fact]
	public void NetTillerSources_ShouldUseNoReflection()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		(Dictionary<string, CSharpSourceFile> sources, Dictionary<string, string> projectFiles) = LoadScope(root);

		// Act
		List<SourceViolation> violations =
		[
			.. sources.Values.SelectMany(file => ReflectionRules.ScanSource(file, ReflectionRules.Allowances)),
			.. projectFiles.SelectMany(pair => ReflectionRules.ScanProjectFile(pair.Key, pair.Value)),
			.. ReflectionRules.CheckAllowances(ReflectionRules.Allowances, sources),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Reflection in the AOT-first NetTiller sources", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Verifies that the scan sees the Core, Drivers, Governance, Health, Leasing, Management, Profiles, Protocol, Resilience and Testing sources and leaves the template-parsing projects out, so that a moved
	/// folder cannot make the rule pass on an empty set.
	/// </summary>
	[Fact]
	public void ReflectionScope_ShouldHoldTheSourcesOfEveryRequiredRootAndNotTheTemplateOrSshTestSupportProjects()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		(Dictionary<string, CSharpSourceFile> sources, Dictionary<string, string> projectFiles) = LoadScope(root);
		IReadOnlyList<SourceViolation> emptyRoots = ReflectionRules.FindEmptyRequiredRoots(sources.Keys);

		// Assert
		Assert.True(sources.Count > 100, $"The scan found only {sources.Count} source files.");
		Assert.True(emptyRoots.Count == 0, ViolationMessage.Describe("Required reflection-scan roots without a scanned file", [.. emptyRoots.Select(static violation => violation.ToString())]));
		Assert.Contains("src/nettiller/Core/NetTillerClient.cs", sources.Keys);
		Assert.Contains("src/nettiller/Core/Drivers/DeviceDriver.cs", sources.Keys);
		Assert.Contains("src/nettiller/Drivers/UmbrellaDriverExtensions.cs", sources.Keys);
		Assert.Contains("src/nettiller/Governance/Approval/ApprovalBuilderExtensions.cs", sources.Keys);
		Assert.Contains("src/nettiller/Governance/AuditChain/AuditChainBuilderExtensions.cs", sources.Keys);
		Assert.Contains("src/nettiller/Governance/DenyLists/DenyListsBuilderExtensions.cs", sources.Keys);
		Assert.Contains("src/nettiller/Governance/PolicyEngine/PolicyEngineBuilderExtensions.cs", sources.Keys);
		Assert.Contains("src/nettiller/Leasing/InMemory/InMemoryLeaseStore.cs", sources.Keys);
		Assert.Contains("src/nettiller/Management/Archive/ConfigArchiver.cs", sources.Keys);
		Assert.Contains("src/nettiller/Profiles/Port/PortStateProfile.cs", sources.Keys);
		Assert.Contains("src/nettiller/Protocol/Ssh/SshOptions.cs", sources.Keys);
		Assert.Contains("src/nettiller/Protocol/Telnet/TelnetCodec.cs", sources.Keys);
		Assert.Contains("src/nettiller/Resilience/ConnectRetryPolicy.cs", sources.Keys);
		Assert.Contains("src/nettiller/Testing/TestProtocolBuilderExtensions.cs", sources.Keys);
		Assert.Contains("src/nettiller/Core/NetTiller.Core.csproj", projectFiles.Keys);
		Assert.Contains("src/nettiller/Drivers/NetTiller.Drivers.csproj", projectFiles.Keys);
		Assert.Contains("src/nettiller/Governance/Approval/NetTiller.Governance.Approval.csproj", projectFiles.Keys);
		Assert.Contains("src/nettiller/Governance/AuditChain/NetTiller.Governance.AuditChain.csproj", projectFiles.Keys);
		Assert.Contains("src/nettiller/Governance/DenyLists/NetTiller.Governance.DenyLists.csproj", projectFiles.Keys);
		Assert.Contains("src/nettiller/Governance/PolicyEngine/NetTiller.Governance.PolicyEngine.csproj", projectFiles.Keys);
		Assert.Contains("src/nettiller/Leasing/InMemory/NetTiller.Leasing.InMemory.csproj", projectFiles.Keys);
		Assert.Contains("src/nettiller/Management/Archive/NetTiller.Management.Archive.csproj", projectFiles.Keys);
		Assert.Contains("src/nettiller/Profiles/NetTiller.Profiles.csproj", projectFiles.Keys);
		Assert.Contains("src/nettiller/Testing/NetTiller.Testing.csproj", projectFiles.Keys);
		Assert.DoesNotContain(sources.Keys, static path => path.StartsWith("src/nettiller/Templates/", StringComparison.Ordinal));
		Assert.DoesNotContain(sources.Keys, static path => path.Contains("/obj/", StringComparison.Ordinal) || path.Contains("/bin/", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the allow-list is well formed (a reason for each entry, each file present and still using a banned construct) and holds exactly the one reader of embedded resources.
	/// </summary>
	[Fact]
	public void AllowList_ShouldBeWellFormedAndHoldOnlyTheEmbeddedTemplateSource()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		(Dictionary<string, CSharpSourceFile> sources, _) = LoadScope(root);

		// Act
		IReadOnlyList<SourceViolation> violations = ReflectionRules.CheckAllowances(ReflectionRules.Allowances, sources);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Malformed reflection allow-list", [.. violations.Select(static violation => violation.ToString())]));
		Assert.Equal(["src/nettiller/Core/Parsing/EmbeddedTemplateSource.cs"], ReflectionRules.Allowances.Select(static allowance => allowance.Path));
	}

	/// <summary>
	/// Control: every banned construct is found, with the file, the line and the pattern that matched.
	/// </summary>
	/// <param name="code">A line of code holding the construct.</param>
	/// <param name="pattern">The id of the pattern expected to match.</param>
	[Theory]
	[InlineData("using System.Reflection;", "system-reflection-using")]
	[InlineData("using System.Reflection.Emit;", "system-reflection-using")]
	[InlineData("global using System.Reflection;", "system-reflection-using")]
	[InlineData("System.Reflection.Assembly a = null!;", "system-reflection-name")]
	[InlineData("MethodInfo method = null!;", "reflection-type")]
	[InlineData("BindingFlags flags = default;", "reflection-type")]
	[InlineData("object o = Activator.CreateInstance(type)!;", "activator")]
	[InlineData("object o = Activator.CreateInstance<Foo>()!;", "activator")]
	[InlineData("object o = ActivatorUtilities.CreateInstance<Foo>(provider);", "activator-utilities")]
	[InlineData("Type? t = Type.GetType(\"Foo\");", "type-gettype")]
	[InlineData("Type t = open.MakeGenericType(arg);", "make-generic")]
	[InlineData("object m = method.MakeGenericMethod(arg);", "make-generic")]
	[InlineData("Assembly a = Assembly.LoadFrom(path);", "assembly-load")]
	[InlineData("Assembly a = Assembly.Load(name);", "assembly-load")]
	[InlineData("AssemblyLoadContext context = AssemblyLoadContext.Default;", "assembly-load-context")]
	[InlineData("string b = AppDomain.CurrentDomain.BaseDirectory;", "appdomain")]
	[InlineData("dynamic value = 1;", "dynamic")]
	[InlineData("Expression<Func<int>> e = () => 1;", "expression-trees")]
	[InlineData("Func<int> f = e.Compile();", "expression-compile")]
	[InlineData("ILGenerator il = null!;", "reflection-emit")]
	[InlineData("object? m = typeof(Foo).GetMethod(\"Bar\");", "member-lookup")]
	[InlineData("object? f = instance.GetType().GetFields();", "member-lookup")]
	[InlineData("object? p = typeof(Foo).GetProperty(\"Bar\");", "type-member-lookup")]
	[InlineData("object? p = instance.GetType().GetProperty(\"Bar\");", "type-member-lookup")]
	[InlineData("handler.DynamicInvoke(arguments);", "delegate-invoke")]
	[InlineData("Stream? s = assembly.GetManifestResourceStream(\"x\");", "manifest-resource")]
	[InlineData("string[] n = typeof(Foo).Assembly.GetManifestResourceNames();", "manifest-resource")]
	[InlineData("object? i = assembly.GetManifestResourceInfo(\"x\");", "manifest-resource")]
	[InlineData("Func<string, Stream?> f = assembly.GetManifestResourceStream;", "manifest-resource")]
	public void Rule_ShouldFlagEveryBannedConstruct(string code, string pattern)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(SAMPLE_PATH, $"namespace GoldBull.NetTiller.Sessions;\r\n\r\ninternal static class Sample\r\n{{\r\n\tprivate static void Run()\r\n\t{{\r\n\t\t{code}\r\n\t}}\r\n}}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = ReflectionRules.ScanSource(file, []);

		// Assert
		Assert.Contains(violations, violation => violation.Rule.EndsWith(pattern, StringComparison.Ordinal) && violation.Line == 7);
		Assert.All(violations, static violation => Assert.Equal(SAMPLE_PATH, violation.File));
	}

	/// <summary>
	/// Control: a finding names the line of the construct and the rule.
	/// </summary>
	[Fact]
	public void Rule_ShouldNameFileLineAndRule()
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(SAMPLE_PATH, "namespace X;\r\n\r\ninternal static class Sample\r\n{\r\n\tprivate static object Run(Type t) => Activator.CreateInstance(t)!;\r\n}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = ReflectionRules.ScanSource(file, []);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(5, violation.Line);
		Assert.Equal("reflection activator", violation.Rule);
		Assert.Contains($"{SAMPLE_PATH}(5)", violation.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: what is not reflection is not a finding: <c>GetType()</c>, <c>JsonElement.GetProperty</c>, names in comments,
	/// documentation and strings, and a call that only looks like a manifest-resource call (a longer method name, an identifier that ends like one).
	/// </summary>
	[Fact]
	public void Rule_ShouldAcceptCodeThatIsNotReflection()
	{
		// Arrange
		const string SOURCE = """
			namespace X;

			/// <summary>Documents Activator.CreateInstance and System.Reflection without using them.</summary>
			internal static class Sample
			{
				// Type.GetType("Foo") and MakeGenericType appear only in this comment.
				private const string TEXT = "Assembly.Load and AppDomain and dynamic are only text";

				// asm.GetManifestResourceStream(name) and asm.GetManifestResourceNames() appear only in this comment.
				private const string RESOURCE_TEXT = "asm.GetManifestResourceNames() and asm.GetManifestResourceInfo are only text";

				private static string Run(object value, System.Text.Json.JsonElement element, Sample asm)
				{
					string name = value.GetType().Name;
					object lookalike = asm.GetManifestResourceStreamAsync(name);
					object other = MyGetManifestResourceNames(name);
					System.Text.Json.JsonElement property = element.GetProperty("name");
					return $"{name} {property} {typeof(Sample).Name}";
				}
			}
			""";
		CSharpSourceFile file = CSharpSourceFile.Parse(SAMPLE_PATH, SOURCE);

		// Act
		IReadOnlyList<SourceViolation> violations = ReflectionRules.ScanSource(file, []);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: an allow-list entry is accepted when it has a reason and names a scanned file that still uses reflection, and
	/// each of the violating shapes fails: no reason, a blank reason, a file that is not scanned, a file that no longer uses
	/// reflection. Two good entries are accepted: the list has no fixed size.
	/// </summary>
	[Fact]
	public void Allowances_ShouldAcceptAnEntryWithAReasonForAFileThatStillNeedsIt()
	{
		// Arrange
		const string HELPER_PATH = "src/nettiller/Core/Helpers/ReflectionHelper.cs";
		const string OTHER_PATH = "src/nettiller/Core/Helpers/OtherHelper.cs";
		const string REFLECTION_SOURCE = "namespace X;\r\ninternal static class L { static object Make(Type t) => Activator.CreateInstance(t)!; }\r\n";
		CSharpSourceFile helper = CSharpSourceFile.Parse(HELPER_PATH, REFLECTION_SOURCE);
		CSharpSourceFile other = CSharpSourceFile.Parse(OTHER_PATH, REFLECTION_SOURCE);
		CSharpSourceFile clean = CSharpSourceFile.Parse(SAMPLE_PATH, "namespace X;\r\ninternal static class O { }\r\n");
		Dictionary<string, CSharpSourceFile> scanned = new(StringComparer.Ordinal)
		{
			[helper.RelativePath] = helper,
			[other.RelativePath] = other,
			[clean.RelativePath] = clean,
		};
		ReflectionAllowance good = new(HELPER_PATH, "Creates a type that is only known by name at start-up.");

		// Act
		IReadOnlyList<SourceViolation> forGood = ReflectionRules.CheckAllowances([good], scanned);
		IReadOnlyList<SourceViolation> forTwoGood = ReflectionRules.CheckAllowances([good, new(OTHER_PATH, "Second helper.")], scanned);
		IReadOnlyList<SourceViolation> forNoReason = ReflectionRules.CheckAllowances([new(HELPER_PATH, " ")], scanned);
		IReadOnlyList<SourceViolation> forMissing = ReflectionRules.CheckAllowances([new(HELPER_PATH + ".missing", "reason")], scanned);
		IReadOnlyList<SourceViolation> forStale = ReflectionRules.CheckAllowances([new(clean.RelativePath, "reason")], scanned);
		IReadOnlyList<SourceViolation> forScan = ReflectionRules.ScanSource(helper, [good]);

		// Assert
		Assert.Empty(forGood);
		Assert.Empty(forTwoGood);
		Assert.Single(forNoReason);
		Assert.Single(forMissing);
		Assert.Single(forStale);
		Assert.Empty(forScan);
	}

	/// <summary>
	/// Control: a file of a vendor driver project that reads a manifest resource itself is a finding (with the rule, the file and the line), while the one allow-listed reader of embedded resources is none, and without its entry it still has the findings
	/// that justify it.
	/// </summary>
	[Fact]
	public void Rule_ShouldFlagAVendorFolderFileThatReadsAManifestResourceButNotTheEmbeddedTemplateSource()
	{
		// Arrange
		const string VENDOR_PATH = "src/nettiller/Drivers/Acme/Templates/AcmeTemplates.cs";
		const string HELPER_PATH = "src/nettiller/Core/Parsing/EmbeddedTemplateSource.cs";
		CSharpSourceFile vendor = CSharpSourceFile.Parse(VENDOR_PATH, "namespace X;\r\ninternal static class AcmeTemplates\r\n{\r\n\tinternal static Stream? Open(string name) => typeof(AcmeTemplates).Assembly.GetManifestResourceStream(name);\r\n}\r\n");
		CSharpSourceFile helper = CSharpSourceFile.Load(ProjectReferenceGraph.Instance.RepositoryRoot, HELPER_PATH);

		// Act
		IReadOnlyList<string> scanned = ReflectionRules.SelectScanned([VENDOR_PATH]);
		IReadOnlyList<SourceViolation> vendorViolations = ReflectionRules.ScanSource(vendor, ReflectionRules.Allowances);
		IReadOnlyList<SourceViolation> helperWithoutEntry = ReflectionRules.ScanSource(helper, []);
		IReadOnlyList<SourceViolation> helperViolations = ReflectionRules.ScanSource(helper, ReflectionRules.Allowances);

		// Assert
		Assert.Equal([VENDOR_PATH], scanned);
		SourceViolation violation = Assert.Single(vendorViolations);
		Assert.Equal(VENDOR_PATH, violation.File);
		Assert.Equal(4, violation.Line);
		Assert.Equal("reflection manifest-resource", violation.Rule);
		Assert.NotEmpty(helperWithoutEntry);
		Assert.All(helperWithoutEntry, static finding => Assert.Equal("reflection manifest-resource", finding.Rule));
		Assert.Empty(helperViolations);
	}

	/// <summary>
	/// Control: a reflection namespace imported for the whole project by its project file or props file is found, and a
	/// props file without one is accepted.
	/// </summary>
	[Fact]
	public void Rule_ShouldFlagAProjectLevelGlobalUsing()
	{
		// Arrange
		const string PROPS = "<Project>\r\n\t<ItemGroup>\r\n\t\t<Using Include=\"System.Text\" />\r\n\t\t<Using Include=\"System.Reflection\" />\r\n\t</ItemGroup>\r\n</Project>\r\n";
		const string CLEAN_PROPS = "<Project>\r\n\t<ItemGroup>\r\n\t\t<Using Include=\"System.Text\" />\r\n\t</ItemGroup>\r\n</Project>\r\n";

		// Act
		IReadOnlyList<SourceViolation> violations = ReflectionRules.ScanProjectFile("src/nettiller/Core/build/Project.props", PROPS);
		IReadOnlyList<SourceViolation> forClean = ReflectionRules.ScanProjectFile("src/nettiller/Core/build/Project.props", CLEAN_PROPS);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(4, violation.Line);
		Assert.Equal("reflection global-using", violation.Rule);
		Assert.Empty(forClean);
	}

	private static ProjectNode Vendor(string name, string relativePath) => new(name, relativePath, ProjectTier.Library, null, []);

	/// <summary>
	/// Reads the files of the scanned folders: the C# sources, and the project, props and targets files whose text can import a
	/// reflection namespace.
	/// </summary>
	/// <param name="root">The absolute path of the repository root.</param>
	/// <returns>The parsed sources and the text of the project files, each by repository-relative path.</returns>
	private static (Dictionary<string, CSharpSourceFile> Sources, Dictionary<string, string> ProjectFiles) LoadScope(string root)
	{
		Dictionary<string, CSharpSourceFile> sources = new(StringComparer.Ordinal);
		Dictionary<string, string> projectFiles = new(StringComparer.Ordinal);

		// An optional root that does not exist yet lists no file, which skips it without a finding.
		foreach (string folder in ReflectionRules.RequiredRoots.Concat(ReflectionRules.OptionalRoots))
		{
			foreach (string path in ReflectionRules.SelectScanned(RepositoryFiles.Enumerate(root, folder)))
			{
				if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
				{
					sources[path] = CSharpSourceFile.Load(root, path);
				}
				else if (path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
					|| path.EndsWith(".props", StringComparison.OrdinalIgnoreCase)
					|| path.EndsWith(".targets", StringComparison.OrdinalIgnoreCase))
				{
					projectFiles[path] = RepositoryFiles.ReadText(root, path) ?? string.Empty;
				}
			}
		}

		return (sources, projectFiles);
	}
}
