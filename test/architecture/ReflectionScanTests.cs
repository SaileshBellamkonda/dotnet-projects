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
/// The scope is every file below <c>src/nettiller/Core</c>, <c>src/nettiller/Governance/Approval</c>, <c>src/nettiller/Governance/AuditChain</c>, <c>src/nettiller/Governance/DenyLists</c>, <c>src/nettiller/Governance/PolicyEngine</c>, <c>src/nettiller/Health</c>, <c>src/nettiller/Leasing</c>, <c>src/nettiller/Profiles</c>, <c>src/nettiller/Protocol</c>, <c>src/nettiller/Resilience</c> and <c>src/nettiller/Testing</c>, plus <c>src/foundation/TextExtract</c>
/// once that folder exists, except the files below a folder that holds the project of an engine-facing layer of a pack (a project with a <c>Workflow</c> or <c>DTFx</c> name segment). The template-parsing projects are not scanned. The controls below feed samples to the same rule
/// function, so a pattern that stopped matching turns the suite red.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class ReflectionScanTests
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
	/// Verifies that the scan sees the Core, Drivers, Governance, Health, Leasing, Profiles, Protocol, Resilience and Testing sources and leaves the template-parsing projects out, so that a moved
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

	/// <summary>
	/// Control: the files below a folder that holds the project of an engine layer (a project with a <c>Workflow</c> or <c>DTFx</c> name segment), at any depth below a scanned root, are outside the scope (the engine-facing layers of a pack
	/// read the attributes of the engine's contracts), and every other file below a root is inside it: a plain source folder named like an engine, a folder or a project name that only starts like an engine or spells it in another case, a
	/// file named like one, and both kinds of root, the required ones and the optional one. A path outside the roots is outside the scope, a root-like folder name included.
	/// </summary>
	/// <param name="path">The repository-relative path.</param>
	/// <param name="scanned">Whether the rule scans the path.</param>
	[Theory]
	[InlineData("src/nettiller/Core/NetTiller.Core.csproj", true)]
	[InlineData("src/nettiller/Core/Sample.cs", true)]
	[InlineData("src/nettiller/Core/Engine/DTFx/X.cs", true)]
	[InlineData("src/nettiller/Core/Deep/Workflow/Y.cs", true)]
	[InlineData("src/nettiller/CoreLike/x.cs", false)]
	[InlineData("src/nettiller/Protocol/NetConf/NetTiller.Protocol.NetConf.csproj", true)]
	[InlineData("src/nettiller/Protocol/NetConf/Client.cs", true)]
	[InlineData("src/nettiller/Protocol/NetConf/Wire/Sample.cs", true)]
	[InlineData("src/nettiller/Protocol/NetConf/Workflow/NetTiller.Protocol.NetConf.Workflow.csproj", false)]
	[InlineData("src/nettiller/Protocol/NetConf/Workflow/Body.cs", false)]
	[InlineData("src/nettiller/Protocol/NetConf/Workflow/Steps/Sample.cs", false)]
	[InlineData("src/nettiller/Protocol/NetConf/DTFx/Activities/NetTiller.Protocol.NetConf.DTFx.Activities.csproj", false)]
	[InlineData("src/nettiller/Protocol/NetConf/DTFx/Activities/Sample.cs", false)]
	[InlineData("src/nettiller/Protocol/NetConf/DTFx/Activities/Internal/Deep.cs", false)]
	[InlineData("src/nettiller/Protocol/NetConf/DTFx/Loose.cs", true)]
	[InlineData("src/nettiller/Protocol/NetConf/WorkflowLike/Sample.cs", true)]
	[InlineData("src/nettiller/Protocol/NetConf/workflow/NetTiller.Protocol.NetConf.workflow.csproj", true)]
	[InlineData("src/nettiller/Protocol/NetConf/workflow/Sample.cs", true)]
	[InlineData("src/nettiller/Protocol/WorkflowTools/NetTiller.Protocol.WorkflowTools.csproj", true)]
	[InlineData("src/nettiller/Protocol/WorkflowTools/Sample.cs", true)]
	[InlineData("src/nettiller/Protocol/Workflow", true)]
	[InlineData("src/nettiller/Protocol/Upper/NetTiller.Protocol.Upper.Workflow.CSPROJ", false)]
	[InlineData("src/nettiller/Protocol/Upper/Sample.cs", false)]
	[InlineData("src/nettiller/Drivers/UmbrellaDriverExtensions.cs", true)]
	[InlineData("src/nettiller/Drivers/NetTiller.Drivers.csproj", true)]
	[InlineData("src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj", true)]
	[InlineData("src/nettiller/Drivers/Acme/Detection/AcmeSignatures.cs", true)]
	[InlineData("src/nettiller/DriversLike/Sample.cs", false)]
	[InlineData("src/nettiller/Drivers", false)]
	[InlineData("src/nettiller/Leasing/InMemory/F.cs", true)]
	[InlineData("src/nettiller/Profiles/Port/D.cs", true)]
	[InlineData("src/nettiller/Testing/T.cs", true)]
	[InlineData("src/nettiller/Testing/NetTiller.Testing.csproj", true)]
	[InlineData("src/nettiller/TestingLike/X.cs", false)]
	[InlineData("src/foundation/TextExtract/Parsing/Sample.cs", true)]
	[InlineData("src/foundation/TextExtractLike/Sample.cs", false)]
	[InlineData("src/nettiller/Templates/TextExtract/Sample.cs", false)]
	[InlineData("src/nettiller/Workflow/Steps/Sample.cs", false)]
	public void SelectScanned_ShouldSkipTheFoldersOfEngineLayersBelowAScannedRootOnly(string path, bool scanned)
	{
		// Arrange
		string[] tree =
		[
			"src/nettiller/Core/NetTiller.Core.csproj",
			"src/nettiller/Core/Sample.cs",
			"src/nettiller/Core/Engine/DTFx/X.cs",
			"src/nettiller/Core/Deep/Workflow/Y.cs",
			"src/nettiller/CoreLike/x.cs",
			"src/nettiller/Protocol/NetConf/NetTiller.Protocol.NetConf.csproj",
			"src/nettiller/Protocol/NetConf/Client.cs",
			"src/nettiller/Protocol/NetConf/Wire/Sample.cs",
			"src/nettiller/Protocol/NetConf/Workflow/NetTiller.Protocol.NetConf.Workflow.csproj",
			"src/nettiller/Protocol/NetConf/Workflow/Body.cs",
			"src/nettiller/Protocol/NetConf/Workflow/Steps/Sample.cs",
			"src/nettiller/Protocol/NetConf/DTFx/Activities/NetTiller.Protocol.NetConf.DTFx.Activities.csproj",
			"src/nettiller/Protocol/NetConf/DTFx/Activities/Sample.cs",
			"src/nettiller/Protocol/NetConf/DTFx/Activities/Internal/Deep.cs",
			"src/nettiller/Protocol/NetConf/DTFx/Loose.cs",
			"src/nettiller/Protocol/NetConf/WorkflowLike/Sample.cs",
			"src/nettiller/Protocol/NetConf/workflow/NetTiller.Protocol.NetConf.workflow.csproj",
			"src/nettiller/Protocol/NetConf/workflow/Sample.cs",
			"src/nettiller/Protocol/WorkflowTools/NetTiller.Protocol.WorkflowTools.csproj",
			"src/nettiller/Protocol/WorkflowTools/Sample.cs",
			"src/nettiller/Protocol/Workflow",
			"src/nettiller/Protocol/Upper/NetTiller.Protocol.Upper.Workflow.CSPROJ",
			"src/nettiller/Protocol/Upper/Sample.cs",
			"src/nettiller/Drivers/UmbrellaDriverExtensions.cs",
			"src/nettiller/Drivers/NetTiller.Drivers.csproj",
			"src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj",
			"src/nettiller/Drivers/Acme/Detection/AcmeSignatures.cs",
			"src/nettiller/DriversLike/Sample.cs",
			"src/nettiller/Drivers",
			"src/nettiller/Leasing/InMemory/F.cs",
			"src/nettiller/Profiles/Port/D.cs",
			"src/nettiller/Testing/T.cs",
			"src/nettiller/Testing/NetTiller.Testing.csproj",
			"src/nettiller/TestingLike/X.cs",
			"src/foundation/TextExtract/Parsing/Sample.cs",
			"src/foundation/TextExtractLike/Sample.cs",
			"src/nettiller/Templates/TextExtract/Sample.cs",
			"src/nettiller/Workflow/Steps/Sample.cs",
		];

		// Act
		IReadOnlyList<string> result = ReflectionRules.SelectScanned(tree);

		// Assert
		Assert.Equal(scanned, result.Contains(path, StringComparer.Ordinal));
	}

	/// <summary>
	/// Control: a reflection call in a protocol-pack satellite below a <c>Workflow</c> folder that holds an engine project is not a finding of the scan (the file and the project file of the satellite are outside the scope),
	/// and the same call beside the pack core is.
	/// </summary>
	[Fact]
	public void Rule_ShouldFlagTheSamePackCoreCallButNotTheSatelliteOne()
	{
		// Arrange
		const string SOURCE = "namespace X;\r\ninternal static class S { static object? A(Type t) => t.GetCustomAttribute(typeof(object)); }\r\n";
		CSharpSourceFile satellite = CSharpSourceFile.Parse("src/nettiller/Protocol/NetConf/Workflow/Steps/Sample.cs", SOURCE);
		CSharpSourceFile core = CSharpSourceFile.Parse("src/nettiller/Protocol/NetConf/Sample.cs", SOURCE);
		string[] tree = [satellite.RelativePath, "src/nettiller/Protocol/NetConf/Workflow/Steps/NetTiller.Protocol.NetConf.Workflow.Steps.csproj", core.RelativePath];

		// Act
		IReadOnlyList<string> scanned = ReflectionRules.SelectScanned(tree);
		List<SourceViolation> violations =
		[
			.. new[] { satellite, core }
				.Where(file => scanned.Contains(file.RelativePath, StringComparer.Ordinal))
				.SelectMany(file => ReflectionRules.ScanSource(file, ReflectionRules.Allowances)),
		];

		// Assert
		Assert.Equal(["src/nettiller/Protocol/NetConf/Sample.cs"], scanned);
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("src/nettiller/Protocol/NetConf/Sample.cs", violation.File);
		Assert.Equal("reflection member-lookup", violation.Rule);
	}

	/// <summary>
	/// Control: the folder of the policy engine project is scanned with everything below it, while a folder that only starts like it, a folder of the same name elsewhere that no root covers and the folder that holds the projects are not;
	/// the same name below Core is scanned because Core is a root.
	/// </summary>
	[Fact]
	public void SelectScanned_ShouldScanTheFolderOfThePolicyEngineProjectAndNotALookAlike()
	{
		// Arrange
		string[] paths =
		[
			"src/nettiller/Governance/PolicyEngine/A.cs",
			"src/nettiller/Governance/PolicyEngine/Internal/B.cs",
			"src/nettiller/Governance/PolicyEngineLike/C.cs",
			"src/nettiller/Governance/D.cs",
			"src/nettiller/GovernanceLike/PolicyEngine/F.cs",
			"src/nettiller/Core/Governance/PolicyEngine/E.cs",
		];

		// Act
		IReadOnlyList<string> scanned = ReflectionRules.SelectScanned(paths);

		// Assert
		Assert.Equal(["src/nettiller/Governance/PolicyEngine/A.cs", "src/nettiller/Governance/PolicyEngine/Internal/B.cs", "src/nettiller/Core/Governance/PolicyEngine/E.cs"], scanned);
	}

	/// <summary>
	/// Control: the folder of the approval project is scanned with everything below it, while a folder that only starts like it, a folder of the same name elsewhere that no root covers and the folder that holds the projects are not;
	/// the same name below Core is scanned because Core is a root.
	/// </summary>
	[Fact]
	public void SelectScanned_ShouldScanTheFolderOfTheApprovalProjectAndNotALookAlike()
	{
		// Arrange
		string[] paths =
		[
			"src/nettiller/Governance/Approval/A.cs",
			"src/nettiller/Governance/Approval/Internal/B.cs",
			"src/nettiller/Governance/ApprovalLike/C.cs",
			"src/nettiller/Governance/D.cs",
			"src/nettiller/GovernanceLike/Approval/F.cs",
			"src/nettiller/Core/Governance/Approval/E.cs",
		];

		// Act
		IReadOnlyList<string> scanned = ReflectionRules.SelectScanned(paths);

		// Assert
		Assert.Equal(["src/nettiller/Governance/Approval/A.cs", "src/nettiller/Governance/Approval/Internal/B.cs", "src/nettiller/Core/Governance/Approval/E.cs"], scanned);
	}

	/// <summary>
	/// Control: the folder of the audit chain project is scanned with everything below it, while a folder that only starts like it, a folder of the same name elsewhere that no root covers and the folder that holds the projects are not;
	/// the same name below Core is scanned because Core is a root.
	/// </summary>
	[Fact]
	public void SelectScanned_ShouldScanTheFolderOfTheAuditChainProjectAndNotALookAlike()
	{
		// Arrange
		string[] paths =
		[
			"src/nettiller/Governance/AuditChain/A.cs",
			"src/nettiller/Governance/AuditChain/Internal/B.cs",
			"src/nettiller/Governance/AuditChainLike/C.cs",
			"src/nettiller/Governance/D.cs",
			"src/nettiller/GovernanceLike/AuditChain/F.cs",
			"src/nettiller/Core/Governance/AuditChain/E.cs",
		];

		// Act
		IReadOnlyList<string> scanned = ReflectionRules.SelectScanned(paths);

		// Assert
		Assert.Equal(["src/nettiller/Governance/AuditChain/A.cs", "src/nettiller/Governance/AuditChain/Internal/B.cs", "src/nettiller/Core/Governance/AuditChain/E.cs"], scanned);
	}

	/// <summary>
	/// Control: the folder of the deny lists project is scanned with everything below it, while a folder that only starts like it, a folder of the same name elsewhere that no root covers and the folder that holds the projects are not;
	/// the same name below Core is scanned because Core is a root.
	/// </summary>
	[Fact]
	public void SelectScanned_ShouldScanTheFolderOfTheDenyListsProjectAndNotALookAlike()
	{
		// Arrange
		string[] paths =
		[
			"src/nettiller/Governance/DenyLists/A.cs",
			"src/nettiller/Governance/DenyLists/Internal/B.cs",
			"src/nettiller/Governance/DenyListsLike/C.cs",
			"src/nettiller/Governance/D.cs",
			"src/nettiller/GovernanceLike/DenyLists/F.cs",
			"src/nettiller/Core/Governance/DenyLists/E.cs",
		];

		// Act
		IReadOnlyList<string> scanned = ReflectionRules.SelectScanned(paths);

		// Assert
		Assert.Equal(["src/nettiller/Governance/DenyLists/A.cs", "src/nettiller/Governance/DenyLists/Internal/B.cs", "src/nettiller/Core/Governance/DenyLists/E.cs"], scanned);
	}

	/// <summary>
	/// Control: a scan that found no file below Core, below the approval, below the audit chain, below the deny lists, below the policy engine, below Health, below Leasing, below Profiles, below Protocol, below Resilience or below Testing is itself a finding, so the rule cannot pass on an
	/// empty set, while a missing optional root is not.
	/// </summary>
	[Fact]
	public void FindEmptyRequiredRoots_WithAnEmptyRoot_ShouldFlagOnlyThatRoot()
	{
		// Arrange
		string[] complete = ["src/nettiller/Core/A.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/Health/H.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/Testing/T.cs"];
		string[] withoutProtocol = ["src/nettiller/Core/A.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/Health/H.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/ProtocolLike/C.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/Testing/T.cs"];
		string[] withoutProfiles = ["src/nettiller/Core/A.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/Health/H.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/ProfilesLike/E.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/Testing/T.cs"];
		string[] withoutLeasing = ["src/nettiller/Core/A.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/Health/H.cs", "src/nettiller/LeasingLike/G.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/Testing/T.cs"];
		string[] withoutResilience = ["src/nettiller/Core/A.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/Health/H.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/ResilienceLike/S.cs", "src/nettiller/Testing/T.cs"];
		string[] withoutTesting = ["src/nettiller/Core/A.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/Health/H.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/TestingLike/X.cs"];
		string[] withoutApproval = ["src/nettiller/Core/A.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/GovernanceLike/Approval/G.cs", "src/nettiller/Governance/ApprovalLike/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Health/H.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/Testing/T.cs"];
		string[] withoutAuditChain = ["src/nettiller/Core/A.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/GovernanceLike/AuditChain/G.cs", "src/nettiller/Governance/AuditChainLike/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Health/H.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/Testing/T.cs"];
		string[] withoutDenyLists = ["src/nettiller/Core/A.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/GovernanceLike/DenyLists/G.cs", "src/nettiller/Governance/DenyListsLike/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Health/H.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/Testing/T.cs"];
		string[] withoutPolicyEngine = ["src/nettiller/Core/A.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/GovernanceLike/PolicyEngine/G.cs", "src/nettiller/Governance/PolicyEngineLike/G.cs", "src/nettiller/Health/H.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/Testing/T.cs"];
		string[] withoutHealth = ["src/nettiller/Core/A.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/HealthLike/I.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/Testing/T.cs"];

		// Act
		IReadOnlyList<SourceViolation> forComplete = ReflectionRules.FindEmptyRequiredRoots(complete);
		IReadOnlyList<SourceViolation> forWithoutProtocol = ReflectionRules.FindEmptyRequiredRoots(withoutProtocol);
		IReadOnlyList<SourceViolation> forWithoutProfiles = ReflectionRules.FindEmptyRequiredRoots(withoutProfiles);
		IReadOnlyList<SourceViolation> forWithoutLeasing = ReflectionRules.FindEmptyRequiredRoots(withoutLeasing);
		IReadOnlyList<SourceViolation> forWithoutHealth = ReflectionRules.FindEmptyRequiredRoots(withoutHealth);
		IReadOnlyList<SourceViolation> forWithoutApproval = ReflectionRules.FindEmptyRequiredRoots(withoutApproval);
		IReadOnlyList<SourceViolation> forWithoutAuditChain = ReflectionRules.FindEmptyRequiredRoots(withoutAuditChain);
		IReadOnlyList<SourceViolation> forWithoutDenyLists = ReflectionRules.FindEmptyRequiredRoots(withoutDenyLists);
		IReadOnlyList<SourceViolation> forWithoutPolicyEngine = ReflectionRules.FindEmptyRequiredRoots(withoutPolicyEngine);
		IReadOnlyList<SourceViolation> forWithoutResilience = ReflectionRules.FindEmptyRequiredRoots(withoutResilience);
		IReadOnlyList<SourceViolation> forWithoutTesting = ReflectionRules.FindEmptyRequiredRoots(withoutTesting);
		IReadOnlyList<SourceViolation> forNothing = ReflectionRules.FindEmptyRequiredRoots([]);

		// Assert
		Assert.Empty(forComplete);
		Assert.Equal("src/nettiller/Protocol", Assert.Single(forWithoutProtocol).File);
		Assert.Equal("src/nettiller/Profiles", Assert.Single(forWithoutProfiles).File);
		Assert.Equal("src/nettiller/Leasing", Assert.Single(forWithoutLeasing).File);
		Assert.Equal("src/nettiller/Health", Assert.Single(forWithoutHealth).File);
		Assert.Equal("src/nettiller/Governance/Approval", Assert.Single(forWithoutApproval).File);
		Assert.Equal("src/nettiller/Governance/AuditChain", Assert.Single(forWithoutAuditChain).File);
		Assert.Equal("src/nettiller/Governance/DenyLists", Assert.Single(forWithoutDenyLists).File);
		Assert.Equal("src/nettiller/Governance/PolicyEngine", Assert.Single(forWithoutPolicyEngine).File);
		Assert.Equal("src/nettiller/Resilience", Assert.Single(forWithoutResilience).File);
		Assert.Equal("src/nettiller/Testing", Assert.Single(forWithoutTesting).File);
		Assert.Equal(ReflectionRules.RequiredRoots.Length, forNothing.Count);
		Assert.DoesNotContain(ReflectionRules.RequiredRoots, static root => ReflectionRules.OptionalRoots.Contains(root));
	}

	/// <summary>
	/// Control: the folder of the drivers is an optional root while no vendor project has moved in (an absent folder is not a finding) and a required root from then on (an absent folder is the finding that the rule would pass on an empty
	/// set); a folder that holds a file satisfies it either way, and a look-alike folder does not. The roots of the other libraries and the text-extraction engine are the same in both states, and the shipped sets hold the folder exactly once.
	/// </summary>
	[Fact]
	public void FindEmptyRequiredRoots_OnTheDriversRoot_ShouldFlagItOnlyWhenItIsRequired()
	{
		// Arrange
		string[] without = ["src/nettiller/Core/A.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Health/H.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/Testing/T.cs"];
		string[] with = [.. without, "src/nettiller/Drivers/Acme/AcmeDriver.cs"];
		string[] lookAlike = [.. without, "src/nettiller/DriversLike/X.cs"];

		// Act
		IReadOnlyList<SourceViolation> optionalAndAbsent = ReflectionRules.FindEmptyRequiredRoots(without, ReflectionRules.RequiredRootsFor(driversRootRequired: false));
		IReadOnlyList<SourceViolation> requiredAndAbsent = ReflectionRules.FindEmptyRequiredRoots(without, ReflectionRules.RequiredRootsFor(driversRootRequired: true));
		IReadOnlyList<SourceViolation> requiredAndLookAlike = ReflectionRules.FindEmptyRequiredRoots(lookAlike, ReflectionRules.RequiredRootsFor(driversRootRequired: true));
		IReadOnlyList<SourceViolation> requiredAndPresent = ReflectionRules.FindEmptyRequiredRoots(with, ReflectionRules.RequiredRootsFor(driversRootRequired: true));

		// Assert
		Assert.Empty(optionalAndAbsent);
		Assert.Equal("src/nettiller/Drivers", Assert.Single(requiredAndAbsent).File);
		Assert.Equal("src/nettiller/Drivers", Assert.Single(requiredAndLookAlike).File);
		Assert.Empty(requiredAndPresent);
		Assert.Equal(["src/nettiller/Core", "src/nettiller/Governance/Approval", "src/nettiller/Governance/AuditChain", "src/nettiller/Governance/DenyLists", "src/nettiller/Governance/PolicyEngine", "src/nettiller/Health", "src/nettiller/Leasing", "src/nettiller/Profiles", "src/nettiller/Protocol", "src/nettiller/Resilience", "src/nettiller/Testing"], ReflectionRules.RequiredRootsFor(driversRootRequired: false));
		Assert.Equal(["src/nettiller/Core", "src/nettiller/Governance/Approval", "src/nettiller/Governance/AuditChain", "src/nettiller/Governance/DenyLists", "src/nettiller/Governance/PolicyEngine", "src/nettiller/Health", "src/nettiller/Leasing", "src/nettiller/Profiles", "src/nettiller/Protocol", "src/nettiller/Resilience", "src/nettiller/Testing", "src/nettiller/Drivers"], ReflectionRules.RequiredRootsFor(driversRootRequired: true));
		Assert.Equal(["src/foundation/TextExtract", "src/nettiller/Drivers"], ReflectionRules.OptionalRootsFor(driversRootRequired: false));
		Assert.Equal(["src/foundation/TextExtract"], ReflectionRules.OptionalRootsFor(driversRootRequired: true));
		Assert.Single(ReflectionRules.RequiredRoots.Concat(ReflectionRules.OptionalRoots), static root => string.Equals(root, "src/nettiller/Drivers", StringComparison.Ordinal));
	}

	/// <summary>
	/// Control: the folder of the drivers is scanned whichever state it is in, so a reflection call seeded in a file of the umbrella package or of a vendor project is a finding with the file, the line and the rule, while the same call in a
	/// folder that only starts like it is not.
	/// </summary>
	/// <param name="path">The repository-relative path that the sample claims to have.</param>
	[Theory]
	[InlineData("src/nettiller/Drivers/UmbrellaDriverExtensions.cs")]
	[InlineData("src/nettiller/Drivers/Acme/AcmeDriver.cs")]
	[InlineData("src/nettiller/Drivers/Acme/Internal/Detection/AcmeSignatures.cs")]
	public void Rule_ShouldFlagAReflectionCallSeededBelowTheDriversFolder(string path)
	{
		// Arrange
		const string SOURCE = "namespace X;\r\n\r\ninternal static class Sample\r\n{\r\n\tprivate static object Run(Type t) => Activator.CreateInstance(t)!;\r\n}\r\n";
		CSharpSourceFile seeded = CSharpSourceFile.Parse(path, SOURCE);
		CSharpSourceFile lookAlike = CSharpSourceFile.Parse("src/nettiller/DriversLike/Sample.cs", SOURCE);

		// Act
		IReadOnlyList<string> scanned = ReflectionRules.SelectScanned([seeded.RelativePath, lookAlike.RelativePath]);
		List<SourceViolation> violations =
		[
			.. new[] { seeded, lookAlike }
				.Where(file => scanned.Contains(file.RelativePath, StringComparer.Ordinal))
				.SelectMany(file => ReflectionRules.ScanSource(file, ReflectionRules.Allowances)),
		];

		// Assert
		Assert.Equal([path], scanned);
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(path, violation.File);
		Assert.Equal(5, violation.Line);
		Assert.Equal("reflection activator", violation.Rule);
	}

	/// <summary>
	/// Verifies that the scan takes a C# source of every vendor driver project that the tree holds (the vendors are found by name, and their number, eleven, is pinned), so a vendor project that moved out of the scanned folder of the drivers cannot escape the rule.
	/// </summary>
	[Fact]
	public void ReflectionScope_ShouldHoldASourceOfEveryVendorDriverProject()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		(Dictionary<string, CSharpSourceFile> sources, _) = LoadScope(graph.RepositoryRoot);
		List<ProjectNode> vendors = VendorDriverRules.FindVendors(graph);

		// Act
		IReadOnlyList<string> unscanned = ReflectionRules.FindVendorsWithoutScannedSource(vendors, sources.Keys);

		// Assert
		Assert.Equal(11, vendors.Count);
		Assert.True(unscanned.Count == 0, ViolationMessage.Describe("Vendor driver projects without a scanned source", unscanned));
	}

	/// <summary>
	/// Control: a vendor project whose folder holds no file that the scan takes is a finding, in the order of the vendors: one that moved out of the folder of the drivers, one whose only files lie in a folder that just starts like its own and one whose
	/// files all lie below a folder that holds an engine project, which the scan skips.
	/// </summary>
	[Fact]
	public void FindVendorsWithoutScannedSource_ShouldFlagAVendorWithoutAScannedFile()
	{
		// Arrange
		ProjectNode moved = Vendor("NetTiller.Drivers.Zed", "src/nettiller/Elsewhere/Zed/NetTiller.Drivers.Zed.csproj");
		ProjectNode lookAlike = Vendor("NetTiller.Drivers.Beta", "src/nettiller/Drivers/Beta/NetTiller.Drivers.Beta.csproj");
		ProjectNode engineOnly = Vendor("NetTiller.Drivers.Gamma", "src/nettiller/Drivers/Gamma/NetTiller.Drivers.Gamma.csproj");
		string[] tree =
		[
			"src/nettiller/Elsewhere/Zed/ZedDriver.cs",
			"src/nettiller/Drivers/BetaLike/BetaDriver.cs",
			"src/nettiller/Drivers/Gamma/Workflow/NetTiller.Drivers.Gamma.Workflow.csproj",
			"src/nettiller/Drivers/Gamma/Workflow/GammaStep.cs",
		];
		string[] scanned = [.. ReflectionRules.SelectScanned(tree).Where(static path => path.EndsWith(".cs", StringComparison.Ordinal))];

		// Act
		IReadOnlyList<string> unscanned = ReflectionRules.FindVendorsWithoutScannedSource([moved, lookAlike, engineOnly], scanned);

		// Assert
		Assert.Equal(["NetTiller.Drivers.Zed", "NetTiller.Drivers.Beta", "NetTiller.Drivers.Gamma"], unscanned);
	}

	/// <summary>
	/// Control: a vendor with a scanned file at any depth below its folder is not a finding, and no vendor is no finding.
	/// </summary>
	[Fact]
	public void FindVendorsWithoutScannedSource_ShouldAcceptAVendorWithAScannedFileAndNoVendor()
	{
		// Arrange
		ProjectNode deep = Vendor("NetTiller.Drivers.Acme", "src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj");
		ProjectNode flat = Vendor("NetTiller.Drivers.Beta", "src/nettiller/Drivers/Beta/NetTiller.Drivers.Beta.csproj");
		string[] scanned = ["src/nettiller/Drivers/Acme/Internal/Detection/AcmeSignatures.cs", "src/nettiller/Drivers/Beta/BetaDriver.cs"];

		// Act
		IReadOnlyList<string> forBoth = ReflectionRules.FindVendorsWithoutScannedSource([deep, flat], scanned);
		IReadOnlyList<string> forNone = ReflectionRules.FindVendorsWithoutScannedSource([], scanned);

		// Assert
		Assert.Empty(forBoth);
		Assert.Empty(forNone);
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
