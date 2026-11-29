// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Tests of the feature verb rule: the repository scan, and probes that prove the rule fails on a seeded violation of each
/// convention and stays quiet on the allowed shapes.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class FeatureVerbRuleTests
{
	private const string BUILDERS =
		"namespace Probe; public interface IFeatureBuilder { } public interface INetTillerBuilder : IFeatureBuilder { } "
		+ "public interface IDriversBuilder : IFeatureBuilder { } public interface IGovernanceBuilder : IFeatureBuilder { } "
		+ "public interface IWiderGovernanceBuilder : IGovernanceBuilder { } public interface IUnrelated { }";

	// The templates scope of the product, which a package that adds templates extends, declared like the other scopes.
	private const string TEMPLATES_BUILDER = "namespace Probe; public interface ITemplatesBuilder : IFeatureBuilder { }";

	private const string VENDOR_FILE = "src/nettiller/Drivers/Acme/AcmeDriverExtensions.cs";

	private static readonly Dictionary<string, string> _seamKinds = new(StringComparer.Ordinal)
	{
		["DRIVER"] = "Keyed",
		["LEASE_COORDINATOR"] = "Exclusive",
		["SESSION_PROTOCOL"] = "ExclusivePerKey",
		["GOVERNANCE"] = "Multi",
		["STATE_SOURCE"] = "Ordered",
		["TEMPLATE_ENGINE"] = "ExclusivePerKey",
	};

	[Fact]
	public void NetTillerVerbs_ShouldFollowTheVerbConventions()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<CSharpSourceFile> files = LoadSources(root);
		IReadOnlyDictionary<string, string> kinds = FeatureVerbRules.ParseSeamKinds(CSharpSourceFile.Load(root, FeatureVerbRules.SEAMS_FILE));
		FrozenSet<string> builders = FeatureVerbRules.FindBuilderInterfaces(files);
		string[] projects = [.. RepositoryFiles.Enumerate(root, FeatureVerbRules.SCAN_ROOT).Where(static path => path.EndsWith(".csproj", StringComparison.Ordinal)).Select(static path => path[..path.LastIndexOf('/')])];

		// Act
		IReadOnlyList<FeatureVerb> verbs = FeatureVerbRules.CollectVerbs(files, builders, path => ProjectFolderOf(projects, path));
		IReadOnlyList<SourceViolation> violations = FeatureVerbRules.Check(verbs, builders, kinds, FeatureVerbRules.Allowances);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("NetTiller feature verbs that break the conventions", [.. violations.Select(static violation => violation.ToString())]));
	}

	[Fact]
	public void NetTillerVerbScan_ShouldSeeTheRootTheScopesAndTheSeams()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<CSharpSourceFile> files = LoadSources(root);

		// Act
		FrozenSet<string> builders = FeatureVerbRules.FindBuilderInterfaces(files);
		IReadOnlyDictionary<string, string> kinds = FeatureVerbRules.ParseSeamKinds(CSharpSourceFile.Load(root, FeatureVerbRules.SEAMS_FILE));
		IReadOnlyList<FeatureVerb> verbs = FeatureVerbRules.CollectVerbs(files, builders, static path => path);

		// Assert
		string[] scopes = ["IFeatureBuilder", "INetTillerBuilder", "IDriversBuilder", "IGovernanceBuilder", "IConfigRulesBuilder", "IStateBuilder", "IObservabilityBuilder", "ICapabilitiesBuilder", "IDecoratorsBuilder", "ITemplatesBuilder"];

		foreach (string scope in scopes)
		{
			Assert.True(builders.Contains(scope), $"The builder interface {scope} was not found.");
		}

		Assert.Equal("ExclusivePerKey", kinds["SESSION_PROTOCOL"]);
		Assert.Equal("ExclusivePerKey", kinds["TEMPLATE_ENGINE"]);
		Assert.Equal("Exclusive", kinds["LEASE_COORDINATOR"]);
		Assert.Equal("Multi", kinds["GOVERNANCE"]);
		Assert.Equal("Ordered", kinds["TRANSPORT_DECORATOR"]);
		Assert.Contains(verbs, static verb => verb.Name == "ConfigureGovernance" && verb.Receiver == "INetTillerBuilder");
		Assert.Contains(verbs, static verb => verb.Name == "UseTextExtractTemplates" && verb.Receiver == "INetTillerBuilder" && verb.Seams.Contains("TEMPLATE_ENGINE") && verb.File == "src/nettiller/Templates/TextExtract/NetTillerTextExtractBuilderExtensions.cs");
		Assert.Equal(["AddFaultInjection", "AddRecording", "UseFakeDeviceProtocol", "UseReplayProtocol"], verbs.Where(static verb => verb.File.StartsWith("src/nettiller/Testing/", StringComparison.Ordinal)).Select(static verb => verb.Name).Order(StringComparer.Ordinal));
		Assert.Contains(verbs, static verb => verb.Name == "UseReplayProtocol" && verb.Receiver == "INetTillerBuilder" && verb.ReturnType == "INetTillerBuilder" && verb.File == "src/nettiller/Testing/TestProtocolBuilderExtensions.cs");
		Assert.Contains(verbs, static verb => verb.Name == "UseFakeDeviceProtocol" && verb.Receiver == "INetTillerBuilder" && verb.ReturnType == "INetTillerBuilder" && verb.File == "src/nettiller/Testing/TestProtocolBuilderExtensions.cs");
		Assert.Contains(verbs, static verb => verb.Name == "AddRecording" && verb.Receiver == "IDecoratorsBuilder" && verb.ReturnType == "IDecoratorsBuilder" && verb.Seams.Contains("TRANSPORT_DECORATOR") && verb.File == "src/nettiller/Testing/TransportDecoratorBuilderExtensions.cs");
		Assert.Contains(verbs, static verb => verb.Name == "AddFaultInjection" && verb.Receiver == "IDecoratorsBuilder" && verb.ReturnType == "IDecoratorsBuilder" && verb.Seams.Contains("TRANSPORT_DECORATOR") && verb.File == "src/nettiller/Testing/TransportDecoratorBuilderExtensions.cs");
		Assert.Contains(verbs, static verb => verb.Name == "RecordFeature" && verb.IsGenericReceiver);
		Assert.Contains(verbs, static verb => verb.Name == "RequireFeature");
	}

	[Theory]
	[InlineData("public static INetTillerBuilder ReplaceThing(this INetTillerBuilder b) => b;", "must start with")]
	[InlineData("public static INetTillerBuilder Userland(this INetTillerBuilder b) => b;", "must start with")]
	[InlineData("public static INetTillerBuilder SetThing(this INetTillerBuilder b) => b;", "must start with")]
	[InlineData("public static IDriversBuilder UseDriver(this IDriversBuilder b) { _ = FeatureSeams.DRIVER; return b; }", "Use is for exclusive seams only")]
	[InlineData("public static IGovernanceBuilder UseGovernance(this IGovernanceBuilder b) { _ = FeatureSeams.GOVERNANCE; return b; }", "Use is for exclusive seams only")]
	[InlineData("public static INetTillerBuilder AddLeases(this INetTillerBuilder b) { _ = FeatureSeams.LEASE_COORDINATOR; return b; }", "Add is for keyed, multi or ordered seams only")]
	[InlineData("public static INetTillerBuilder AddProtocol(this INetTillerBuilder b) { _ = FeatureSeams.SESSION_PROTOCOL; return b; }", "Add is for keyed, multi or ordered seams only")]
	[InlineData("public static INetTillerBuilder RemoveLeases(this INetTillerBuilder b) { _ = FeatureSeams.LEASE_COORDINATOR; return b; }", "Remove is for keyed, multi or ordered seams only")]
	[InlineData("public static INetTillerBuilder ConfigureDrivers(this INetTillerBuilder b, Action<Unrelated> configure) => b;", "takes exactly one Action<I...Builder>")]
	[InlineData("public static INetTillerBuilder ConfigureDrivers(this INetTillerBuilder b, Action<IUnrelated> configure) => b;", "takes exactly one Action<I...Builder>")]
	[InlineData("public static INetTillerBuilder ConfigureDrivers(this INetTillerBuilder b, Action<IDriversBuilder> configure, int extra) => b;", "takes exactly one Action<I...Builder>")]
	[InlineData("public static INetTillerBuilder ConfigureDrivers(this INetTillerBuilder b) => b;", "takes exactly one Action<I...Builder>")]
	[InlineData("public static void ConfigureDrivers(this INetTillerBuilder b, Action<IDriversBuilder> configure) { }", "must return its receiver type INetTillerBuilder")]
	[InlineData("public static INetTillerBuilder AddDriver(this IDriversBuilder b) => null!;", "must return its receiver type IDriversBuilder")]
	[InlineData("public static IDriversBuilder AddDriver(this IDriversBuilder b) { _ = FeatureSeams.NOT_A_SEAM; return b; }", "has no declared kind")]
	[InlineData("public static INetTillerBuilder AddEngine(this INetTillerBuilder b) { _ = FeatureSeams.TEMPLATE_ENGINE; return b; }", "'AddEngine' changes the ExclusivePerKey seam TEMPLATE_ENGINE: Add is for keyed, multi or ordered seams only; use Use.")]
	[InlineData("public static INetTillerBuilder RemoveEngine(this INetTillerBuilder b) { _ = FeatureSeams.TEMPLATE_ENGINE; return b; }", "'RemoveEngine' changes the ExclusivePerKey seam TEMPLATE_ENGINE: Remove is for keyed, multi or ordered seams only; use Use.")]
	public void Check_OnASeededViolation_ReportsIt(string method, string expectedFragment)
	{
		// Arrange
		CSharpSourceFile[] sources = [Source("src/nettiller/Probe/Builders.cs", BUILDERS), Source("src/nettiller/Probe/Verbs.cs", Verbs(method))];

		// Act
		IReadOnlyList<SourceViolation> violations = Run(sources);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Contains(expectedFragment, violation.Detail, StringComparison.Ordinal);
		Assert.Equal(FeatureVerbRules.RULE, violation.Rule);
		Assert.Equal("src/nettiller/Probe/Verbs.cs", violation.File);
	}

	[Theory]
	[InlineData("public static INetTillerBuilder UseLeases(this INetTillerBuilder b) { _ = FeatureSeams.LEASE_COORDINATOR; return b; }")]
	[InlineData("public static INetTillerBuilder UseProtocol(this INetTillerBuilder b) { _ = FeatureSeams.SESSION_PROTOCOL; return b; }")]
	[InlineData("public static INetTillerBuilder UpdateProtocol(this INetTillerBuilder b) { _ = FeatureSeams.SESSION_PROTOCOL; return b; }")]
	[InlineData("public static INetTillerBuilder UpdateLeases(this INetTillerBuilder b) { _ = FeatureSeams.LEASE_COORDINATOR; return b; }")]
	[InlineData("public static IDriversBuilder AddDriver(this IDriversBuilder b) { _ = FeatureSeams.DRIVER; return b; }")]
	[InlineData("public static IDriversBuilder RemoveDriver(this IDriversBuilder b) { _ = FeatureSeams.DRIVER; return b; }")]
	[InlineData("public static IGovernanceBuilder AddPolicy(this IGovernanceBuilder b) { _ = FeatureSeams.GOVERNANCE; return b; }")]
	[InlineData("public static INetTillerBuilder AddStateSource(this INetTillerBuilder b) { _ = FeatureSeams.STATE_SOURCE; return b; }")]
	[InlineData("public static IWiderGovernanceBuilder AddWide(this IWiderGovernanceBuilder b) => b;")]
	[InlineData("public static INetTillerBuilder ConfigureDrivers(this INetTillerBuilder b, Action<IDriversBuilder> configure) => b;")]
	[InlineData("public static INetTillerBuilder RemoveDefaults(this INetTillerBuilder b) => b;")]
	[InlineData("public static IHealthChecksBuilder AddHealthChecks(this INetTillerBuilder b) => null!;")]
	[InlineData("public static TBuilder RecordFeature<TBuilder>(this TBuilder b) where TBuilder : IFeatureBuilder => b;")]
	[InlineData("public static TBuilder RecordFinding<TBuilder>(this TBuilder b) where TBuilder : IFeatureBuilder => b;")]
	[InlineData("public static INetTillerBuilder RequireFeature(this INetTillerBuilder b, string seam, string key) => b;")]
	[InlineData("public static IServiceCollection AddThing(this IServiceCollection services) => services;")]
	[InlineData("public static IUnrelated Replace(this IUnrelated value) => value;")]
	[InlineData("public static T Replace<T>(this T value) => value;")]
	[InlineData("internal static INetTillerBuilder ReplaceThing(this INetTillerBuilder b) => b;")]
	[InlineData("public INetTillerBuilder ReplaceThing(INetTillerBuilder b) => b;")]
	[InlineData("public static INetTillerBuilder ReplaceThing(INetTillerBuilder b) => b;")]
	[InlineData("public static INetTillerBuilder UseEngine(this INetTillerBuilder b) { _ = FeatureSeams.TEMPLATE_ENGINE; return b; }")]
	[InlineData("public static INetTillerBuilder UpdateEngine(this INetTillerBuilder b) { _ = FeatureSeams.TEMPLATE_ENGINE; return b; }")]
	public void Check_OnAnAllowedShape_ReportsNothing(string method)
	{
		// Arrange
		CSharpSourceFile[] sources = [Source("src/nettiller/Probe/Builders.cs", BUILDERS), Source("src/nettiller/Probe/Verbs.cs", Verbs(method))];

		// Act
		IReadOnlyList<SourceViolation> violations = Run(sources);

		// Assert
		Assert.Empty(violations);
	}

	[Theory]
	[InlineData("public static INetTillerBuilder AddWidget(this INetTillerBuilder b) { _ = AcmeSeams.WIDGET; return b; }")]
	[InlineData("public static INetTillerBuilder UseWidget(this INetTillerBuilder b) { _ = AcmeSeams.WIDGET; return b; }")]
	public void Check_OnAVerbOnASeamOfAPackage_ChecksTheShapeOnly(string method)
	{
		// Arrange
		CSharpSourceFile[] sources =
		[
			Source("src/nettiller/Probe/Builders.cs", BUILDERS),
			Source("src/nettiller/Probe/Verbs.cs", Verbs(method)),
		];

		// Act
		IReadOnlyList<SourceViolation> violations = Run(sources);

		// Assert
		Assert.Empty(violations);
	}

	[Fact]
	public void Check_OnAVerbInAnInternalClass_ReportsNothing()
	{
		// Arrange
		CSharpSourceFile[] sources =
		[
			Source("src/nettiller/Probe/Builders.cs", BUILDERS),
			Source("src/nettiller/Probe/Verbs.cs", "namespace Probe; internal static class V { public static INetTillerBuilder ReplaceThing(this INetTillerBuilder b) => b; }"),
		];

		// Act
		IReadOnlyList<SourceViolation> violations = Run(sources);

		// Assert
		Assert.Empty(violations);
	}

	[Fact]
	public void Check_OnTheSameVerbNameInTwoProjects_ReportsTheAmbiguity()
	{
		// Arrange
		string verb = "public static IDriversBuilder AddThing(this IDriversBuilder b) => b;";
		CSharpSourceFile[] sources =
		[
			Source("src/nettiller/Probe/Builders.cs", BUILDERS),
			Source("src/nettiller/First/Verbs.cs", Verbs(verb)),
			Source("src/nettiller/Second/Verbs.cs", Verbs(verb)),
		];

		// Act
		IReadOnlyList<SourceViolation> violations = Run(sources, projectOf: static path => path[..path.LastIndexOf('/')]);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Contains("defined in more than one project", violation.Detail, StringComparison.Ordinal);
		Assert.Equal("src/nettiller/Second/Verbs.cs", violation.File);
	}

	[Fact]
	public void Check_OnTheSameVerbNameOnTwoDifferentScopes_ReportsNothing()
	{
		// Arrange
		CSharpSourceFile[] sources =
		[
			Source("src/nettiller/Probe/Builders.cs", BUILDERS),
			Source("src/nettiller/First/Verbs.cs", Verbs("public static IDriversBuilder AddThing(this IDriversBuilder b) => b;")),
			Source("src/nettiller/Second/Verbs.cs", Verbs("public static IGovernanceBuilder AddThing(this IGovernanceBuilder b) => b;")),
		];

		// Act
		IReadOnlyList<SourceViolation> violations = Run(sources, projectOf: static path => path[..path.LastIndexOf('/')]);

		// Assert
		Assert.Empty(violations);
	}

	[Fact]
	public void Check_OnAnAllowanceThatCoversAViolation_ReportsNothing()
	{
		// Arrange
		CSharpSourceFile[] sources = [Source("src/nettiller/Probe/Builders.cs", BUILDERS), Source("src/nettiller/Probe/Verbs.cs", Verbs("public static INetTillerBuilder ReplaceThing(this INetTillerBuilder b) => b;"))];
		FeatureVerbAllowance[] allowances = [new("ReplaceThing", "Removed with the next change.")];

		// Act
		IReadOnlyList<SourceViolation> violations = Run(sources, allowances);

		// Assert
		Assert.Empty(violations);
	}

	[Fact]
	public void Check_OnAnAllowanceThatNoVerbNeedsAnyMore_ReportsTheStaleEntry()
	{
		// Arrange
		CSharpSourceFile[] sources = [Source("src/nettiller/Probe/Builders.cs", BUILDERS), Source("src/nettiller/Probe/Verbs.cs", Verbs("public static INetTillerBuilder AddThing(this INetTillerBuilder b) => b;"))];
		FeatureVerbAllowance[] allowances = [new("ReplaceThing", "Removed with the next change.")];

		// Act
		IReadOnlyList<SourceViolation> violations = Run(sources, allowances);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Contains("allowance for 'ReplaceThing' is not needed any more", violation.Detail, StringComparison.Ordinal);
	}

	[Fact]
	public void FindBuilderInterfaces_OnATransitiveDerivation_FindsTheWholeFamilyAndNothingElse()
	{
		// Arrange
		CSharpSourceFile source = Source("src/nettiller/Probe/Builders.cs", BUILDERS);

		// Act
		FrozenSet<string> builders = FeatureVerbRules.FindBuilderInterfaces([source]);

		// Assert
		Assert.Equal(["IDriversBuilder", "IFeatureBuilder", "IGovernanceBuilder", "INetTillerBuilder", "IWiderGovernanceBuilder"], builders.Order(StringComparer.Ordinal));
	}

	[Fact]
	public void ParseSeamKinds_OnADictionaryInitializer_MapsEachConstantToItsKind()
	{
		// Arrange
		CSharpSourceFile source = Source(
			"src/nettiller/Probe/Seams.cs",
			"namespace Probe; public static class FeatureSeams { public const string A = \"a\"; public const string B = \"b\"; "
			+ "private static readonly Dictionary<string, SeamKind> _kinds = new() { [A] = SeamKind.Exclusive, [B] = SeamKind.Multi }; }");

		// Act
		IReadOnlyDictionary<string, string> kinds = FeatureVerbRules.ParseSeamKinds(source);

		// Assert
		Assert.Equal(2, kinds.Count);
		Assert.Equal("Exclusive", kinds["A"]);
		Assert.Equal("Multi", kinds["B"]);
	}

	/// <summary>
	/// Verifies, on the tree, that the methods that the collection builders declare start with a collection verb and that their properties are read-only; the rule fails when a listed interface is not found, so it cannot pass on
	/// an empty set.
	/// </summary>
	[Fact]
	public void CollectionBuilders_OnTheTree_ShouldDeclareCollectionVerbsAndReadOnlyProperties()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<CSharpSourceFile> files = LoadSources(root);

		// Act
		IReadOnlyList<SourceViolation> violations = FeatureVerbRules.CheckCollectionBuilders(files, FeatureVerbRules.CollectionBuilders);

		// Assert
		Assert.Equal(["IDriversBuilder", "ITemplatesBuilder"], FeatureVerbRules.CollectionBuilders);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Members of the collection builders that break the conventions", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Verifies the members that a collection builder may declare: methods that start with Add, Remove or Update followed by a capital letter (or the bare verb), read-only properties, and members that its base interfaces declare,
	/// which are not read.
	/// </summary>
	[Fact]
	public void CheckCollectionBuilders_OnAllowedMembers_ReportsNothing()
	{
		// Arrange
		CSharpSourceFile builders = Source(
			"src/nettiller/Probe/Builders.cs",
			"namespace Probe; public interface IFeatureBuilder { IFeatureBuilder Replace(); string Name { get; set; } } public interface IDriversBuilder : IFeatureBuilder "
			+ "{ IDriversBuilder Add(string owner); IDriversBuilder Remove(string owner); IDriversBuilder RemoveGroup(string owner, string group); IDriversBuilder Update(string owner); IDriversBuilder UpdateAll(); "
			+ "int Count { get; } string Label => string.Empty; }");

		// Act
		IReadOnlyList<SourceViolation> violations = FeatureVerbRules.CheckCollectionBuilders([builders], ["IDriversBuilder"]);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a method of a collection builder that does not start with a collection verb is reported, with its name and the interface: another verb of the family (<c>Use</c>, <c>Configure</c>), a retired one
	/// (<c>Replace</c>), a name without a verb, and a name whose verb is followed by a lower-case letter.
	/// </summary>
	/// <param name="method">The method declaration.</param>
	[Theory]
	[InlineData("IDriversBuilder Replace(string owner);")]
	[InlineData("IDriversBuilder Set(string owner);")]
	[InlineData("IDriversBuilder UseDriver(string owner);")]
	[InlineData("IDriversBuilder ConfigureDrivers(string owner);")]
	[InlineData("IDriversBuilder Adds(string owner);")]
	[InlineData("IDriversBuilder Addition(string owner);")]
	[InlineData("IDriversBuilder Removed(string owner);")]
	[InlineData("IDriversBuilder updateAll();")]
	public void CheckCollectionBuilders_OnAMethodWithoutACollectionVerb_ReportsIt(string method)
	{
		// Arrange
		CSharpSourceFile builders = Source("src/nettiller/Probe/Builders.cs", $"namespace Probe; public interface IDriversBuilder {{ {method} }}");

		// Act
		IReadOnlyList<SourceViolation> violations = FeatureVerbRules.CheckCollectionBuilders([builders], ["IDriversBuilder"]);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(FeatureVerbRules.RULE, violation.Rule);
		Assert.Equal("src/nettiller/Probe/Builders.cs", violation.File);
		Assert.Contains("IDriversBuilder.", violation.Detail, StringComparison.Ordinal);
		Assert.Contains("must start with Add, Remove or Update followed by a capital letter", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a property or indexer of a collection builder that can be written is reported: a setter or an init accessor, whatever the type.
	/// </summary>
	/// <param name="member">The member declaration.</param>
	[Theory]
	[InlineData("int Count { get; set; }")]
	[InlineData("string Label { get; init; }")]
	[InlineData("string Label { set; }")]
	[InlineData("string this[int index] { get; set; }")]
	public void CheckCollectionBuilders_OnAWritableProperty_ReportsIt(string member)
	{
		// Arrange
		CSharpSourceFile builders = Source("src/nettiller/Probe/Builders.cs", $"namespace Probe; public interface IDriversBuilder {{ {member} }}");

		// Act
		IReadOnlyList<SourceViolation> violations = FeatureVerbRules.CheckCollectionBuilders([builders], ["IDriversBuilder"]);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Contains("must be read-only", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the rule reads every listed interface and fails on one that no source declares, so a rename or a deletion cannot make it pass on an empty set.
	/// </summary>
	[Fact]
	public void CheckCollectionBuilders_OnAListedInterfaceThatIsNotDeclared_ReportsIt()
	{
		// Arrange
		CSharpSourceFile builders = Source("src/nettiller/Probe/Builders.cs", "namespace Probe; public interface IDriversBuilder { IDriversBuilder Add(string owner); } public interface ITemplatesBuilder { ITemplatesBuilder Replace(string owner); }");

		// Act
		IReadOnlyList<SourceViolation> violations = FeatureVerbRules.CheckCollectionBuilders([builders], ["IDriversBuilder", "ITemplatesBuilder", "IMissingBuilder"]);

		// Assert
		Assert.Equal(2, violations.Count);
		Assert.Contains("ITemplatesBuilder.Replace", violations[0].Detail, StringComparison.Ordinal);
		Assert.Contains("'IMissingBuilder' is not declared in the sources", violations[1].Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the members of the templates builder as the core declares them are accepted by the rule of the collection builders: four methods that start with Add, Remove or Update and one read-only property.
	/// </summary>
	[Fact]
	public void CheckCollectionBuilders_OnTheShapeOfTheTemplatesBuilder_ReportsNothing()
	{
		// Arrange
		CSharpSourceFile builders = Source(
			"src/nettiller/Probe/Builders.cs",
			"namespace Probe; public interface IFeatureBuilder { } public interface ITemplatesBuilder : IFeatureBuilder { IReadOnlyCollection<string> ReadableFormats { get; } ITemplatesBuilder AddPack(string owner, TemplatePack pack); "
			+ "ITemplatesBuilder RemovePack(string owner, string packId); ITemplatesBuilder UpdateTemplate(string owner, string platform, string templateName, string content); "
			+ "ITemplatesBuilder RemoveTemplate(string owner, string platform, string templateName); }");

		// Act
		IReadOnlyList<SourceViolation> violations = FeatureVerbRules.CheckCollectionBuilders([builders], ["ITemplatesBuilder"]);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a templates builder that breaks the convention is reported against the interface: a method that does not start with a collection verb (a retired one, one of another verb of the family, one without a verb)
	/// and a property that can be written.
	/// </summary>
	/// <param name="member">The member declaration.</param>
	/// <param name="detailStart">The start of the text of the finding.</param>
	[Theory]
	[InlineData("ITemplatesBuilder ReplacePack(string owner, TemplatePack pack);", "ITemplatesBuilder.ReplacePack must start with Add, Remove or Update followed by a capital letter")]
	[InlineData("ITemplatesBuilder UseTemplates(string owner);", "ITemplatesBuilder.UseTemplates must start with Add, Remove or Update followed by a capital letter")]
	[InlineData("ITemplatesBuilder Templates(string owner);", "ITemplatesBuilder.Templates must start with Add, Remove or Update followed by a capital letter")]
	[InlineData("IReadOnlyCollection<string> ReadableFormats { get; set; }", "ITemplatesBuilder.ReadableFormats must be read-only")]
	[InlineData("IReadOnlyCollection<string> ReadableFormats { get; init; }", "ITemplatesBuilder.ReadableFormats must be read-only")]
	public void CheckCollectionBuilders_OnATemplatesBuilderThatBreaksTheConvention_ReportsItAgainstTheInterface(string member, string detailStart)
	{
		// Arrange
		CSharpSourceFile builders = Source("src/nettiller/Probe/Builders.cs", $"namespace Probe; public interface IFeatureBuilder {{ }} public interface ITemplatesBuilder : IFeatureBuilder {{ ITemplatesBuilder AddPack(string owner); {member} }}");

		// Act
		IReadOnlyList<SourceViolation> violations = FeatureVerbRules.CheckCollectionBuilders([builders], ["ITemplatesBuilder"]);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(FeatureVerbRules.RULE, violation.Rule);
		Assert.Equal("src/nettiller/Probe/Builders.cs", violation.File);
		Assert.StartsWith(detailStart, violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies which names are helpers and not verbs, written as literals.
	/// </summary>
	[Fact]
	public void IsHelperName_OnNames_JudgesTheThreeHelpers()
	{
		// Arrange
		string[] helpers = ["RecordFeature", "RecordFinding", "RequireFeature"];
		string[] verbs = ["AddThing", "RecordFeatures", "recordfeature", "Record", "UseSshProtocol"];

		// Act
		string[] missed = [.. helpers.Where(static name => !FeatureVerbRules.IsHelperName(name))];
		string[] wrong = [.. verbs.Where(static name => FeatureVerbRules.IsHelperName(name))];

		// Assert
		Assert.Empty(missed);
		Assert.Empty(wrong);
	}

	/// <summary>
	/// Verifies, on the tree, that the scan reads the folder of the drivers: the verbs of the umbrella package are collected on the drivers scope and on the templates scope and are attributed to the project of the umbrella, so the vendor projects
	/// that move in below it are read the same way.
	/// </summary>
	[Fact]
	public void NetTillerVerbScan_ShouldSeeTheUmbrellaVerbsOfTheDriversFolder()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<CSharpSourceFile> files = LoadSources(root);
		FrozenSet<string> builders = FeatureVerbRules.FindBuilderInterfaces(files);
		string[] projects = [.. RepositoryFiles.Enumerate(root, FeatureVerbRules.SCAN_ROOT).Where(static path => path.EndsWith(".csproj", StringComparison.Ordinal)).Select(static path => path[..path.LastIndexOf('/')])];

		// Act
		IReadOnlyList<FeatureVerb> verbs = FeatureVerbRules.CollectVerbs(files, builders, path => ProjectFolderOf(projects, path));

		// Assert
		foreach (string name in new[] { "AddDefaultDrivers", "AddLinuxDrivers", "RemoveDefaultDrivers" })
		{
			Assert.Contains(verbs, verb => verb.Name == name && verb.Receiver == "IDriversBuilder" && verb.File == "src/nettiller/Drivers/UmbrellaDriverExtensions.cs" && verb.Project == "src/nettiller/Drivers");
		}

		foreach (string name in new[] { "AddDefaultTemplates", "RemoveDefaultTemplates" })
		{
			Assert.Contains(verbs, verb => verb.Name == name && verb.Receiver == "ITemplatesBuilder" && verb.File == "src/nettiller/Drivers/UmbrellaTemplateExtensions.cs" && verb.Project == "src/nettiller/Drivers");
		}
	}

	/// <summary>
	/// Verifies that the verbs of the umbrella package on the templates scope, which name no seam and return their receiver, are collected on that scope and are accepted, and that the same verb declared to return another scope is reported.
	/// </summary>
	/// <param name="returnType">The type that the second verb declares as its return type.</param>
	/// <param name="returned">The expression that the second verb returns.</param>
	/// <param name="violationCount">The number of findings that the second verb causes.</param>
	[Theory]
	[InlineData("ITemplatesBuilder", "templates", 0)]
	[InlineData("INetTillerBuilder", "null!", 1)]
	public void Check_OnTheUmbrellaVerbsOfTheTemplatesScope_AcceptsThemOnlyWhenTheyReturnTheirReceiver(string returnType, string returned, int violationCount)
	{
		// Arrange
		string verbs = "public static ITemplatesBuilder AddDefaultTemplates(this ITemplatesBuilder templates) { return templates; }\r\n\t"
			+ $"public static {returnType} RemoveDefaultTemplates(this ITemplatesBuilder templates) {{ return {returned}; }}";
		CSharpSourceFile[] sources =
		[
			Source("src/nettiller/Probe/Builders.cs", BUILDERS),
			Source("src/nettiller/Probe/Templates.cs", TEMPLATES_BUILDER),
			Source("src/nettiller/Drivers/UmbrellaTemplateExtensions.cs", VendorVerbs(verbs)),
		];
		FrozenSet<string> builders = FeatureVerbRules.FindBuilderInterfaces(sources);

		// Act
		IReadOnlyList<FeatureVerb> collected = FeatureVerbRules.CollectVerbs(sources, builders, static _ => "src/nettiller/Drivers");
		IReadOnlyList<SourceViolation> violations = Run(sources);

		// Assert
		Assert.Equal(["AddDefaultTemplates", "RemoveDefaultTemplates"], collected.Select(static verb => verb.Name));
		Assert.Equal(["ITemplatesBuilder", "ITemplatesBuilder"], collected.Select(static verb => verb.Receiver));
		Assert.Equal(violationCount, violations.Count);
	}

	/// <summary>
	/// Verifies that the verbs of a vendor driver project are judged like any other: on the drivers scope and on a templates scope, verbs that follow the conventions against the seam table of the core, and a verb on a seam of the vendor's own, which is
	/// checked for shape only, are accepted, and the scan finds each of them.
	/// </summary>
	[Fact]
	public void Check_OnVendorVerbsOfTheDriversAndTemplatesScopes_AcceptsTheConformingShapes()
	{
		// Arrange
		CSharpSourceFile[] sources =
		[
			Source("src/nettiller/Probe/Builders.cs", BUILDERS),
			Source("src/nettiller/Probe/Templates.cs", TEMPLATES_BUILDER),
			Source(
				VENDOR_FILE,
				VendorVerbs(
					"public static IDriversBuilder AddAcmeDrivers(this IDriversBuilder b) { _ = FeatureSeams.DRIVER; return b; }\r\n\t"
					+ "public static IDriversBuilder RemoveAcmeDrivers(this IDriversBuilder b) { _ = FeatureSeams.DRIVER; return b; }\r\n\t"
					+ "public static ITemplatesBuilder AddAcmeTemplates(this ITemplatesBuilder b) { _ = AcmeSeams.WIDGETS; return b; }\r\n\t"
					+ "public static ITemplatesBuilder UseAcmeTemplate(this ITemplatesBuilder b) { _ = FeatureSeams.TEMPLATE_ENGINE; return b; }")),
		];
		FrozenSet<string> builders = FeatureVerbRules.FindBuilderInterfaces(sources);

		// Act
		IReadOnlyList<FeatureVerb> verbs = FeatureVerbRules.CollectVerbs(sources, builders, static _ => "src/nettiller/Drivers/Acme");
		IReadOnlyList<SourceViolation> violations = Run(sources);

		// Assert
		Assert.Equal(["AddAcmeDrivers", "RemoveAcmeDrivers", "AddAcmeTemplates", "UseAcmeTemplate"], verbs.Select(static verb => verb.Name));
		Assert.Equal(["IDriversBuilder", "IDriversBuilder", "ITemplatesBuilder", "ITemplatesBuilder"], verbs.Select(static verb => verb.Receiver));
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a vendor verb that breaks a convention is reported with the file, the line and the exact text, when it is judged against the seam table of the core (a keyed, an exclusive, an exclusive-per-key or a multi seam), and when it
	/// does not start with a verb or does not return its receiver on either scope.
	/// </summary>
	/// <param name="verb">The method of the vendor verb.</param>
	/// <param name="detail">The text of the finding.</param>
	[Theory]
	[InlineData("public static IDriversBuilder UseAcmeDrivers(this IDriversBuilder b) { _ = FeatureSeams.DRIVER; return b; }", "'UseAcmeDrivers' selects the Keyed seam DRIVER: Use is for exclusive seams only; use Add.")]
	[InlineData("public static IDriversBuilder AddAcmeLease(this IDriversBuilder b) { _ = FeatureSeams.LEASE_COORDINATOR; return b; }", "'AddAcmeLease' changes the Exclusive seam LEASE_COORDINATOR: Add is for keyed, multi or ordered seams only; use Use.")]
	[InlineData("public static ITemplatesBuilder AddAcmeTemplate(this ITemplatesBuilder b) { _ = FeatureSeams.TEMPLATE_ENGINE; return b; }", "'AddAcmeTemplate' changes the ExclusivePerKey seam TEMPLATE_ENGINE: Add is for keyed, multi or ordered seams only; use Use.")]
	[InlineData("public static ITemplatesBuilder UseAcmeTemplates(this ITemplatesBuilder b) { _ = FeatureSeams.GOVERNANCE; return b; }", "'UseAcmeTemplates' selects the Multi seam GOVERNANCE: Use is for exclusive seams only; use Add.")]
	[InlineData("public static INetTillerBuilder AddAcmeDrivers(this IDriversBuilder b) { _ = FeatureSeams.DRIVER; return null!; }", "'AddAcmeDrivers' must return its receiver type IDriversBuilder so calls chain; it returns INetTillerBuilder.")]
	[InlineData("public static IDriversBuilder AddAcmeTemplates(this ITemplatesBuilder b) { _ = AcmeSeams.WIDGETS; return null!; }", "'AddAcmeTemplates' must return its receiver type ITemplatesBuilder so calls chain; it returns IDriversBuilder.")]
	[InlineData("public static IDriversBuilder AcmeDrivers(this IDriversBuilder b) => b;", "'AcmeDrivers' must start with Use, Add, Remove, Update or Configure followed by a capital letter.")]
	public void Check_OnAVendorVerbThatBreaksAConvention_ReportsItAgainstTheCoreTable(string verb, string detail)
	{
		// Arrange
		CSharpSourceFile[] sources =
		[
			Source("src/nettiller/Probe/Builders.cs", BUILDERS),
			Source("src/nettiller/Probe/Templates.cs", TEMPLATES_BUILDER),
			Source(VENDOR_FILE, VendorVerbs(verb)),
		];

		// Act
		IReadOnlyList<SourceViolation> violations = Run(sources);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(VENDOR_FILE, violation.File);
		Assert.Equal(5, violation.Line);
		Assert.Equal(detail, violation.Detail);
	}

	/// <summary>
	/// Verifies that the same verb name on the drivers scope in the umbrella package and in a vendor project, which sit one below the other in the folders, is reported as ambiguous, and that different names in the umbrella and in two
	/// vendors are not.
	/// </summary>
	[Fact]
	public void Check_OnTheSameVerbNameInTheUmbrellaAndInAVendor_ReportsTheAmbiguityAndOnlyThen()
	{
		// Arrange
		CSharpSourceFile builders = Source("src/nettiller/Probe/Builders.cs", BUILDERS);
		const string LINUX_VERB = "public static IDriversBuilder AddLinuxDrivers(this IDriversBuilder b) { _ = FeatureSeams.DRIVER; return b; }";
		CSharpSourceFile[] clashing =
		[
			builders,
			Source("src/nettiller/Drivers/UmbrellaVerbs.cs", VendorVerbs(LINUX_VERB)),
			Source("src/nettiller/Drivers/Linux/LinuxVerbs.cs", VendorVerbs(LINUX_VERB)),
		];
		CSharpSourceFile[] distinct =
		[
			builders,
			Source("src/nettiller/Drivers/UmbrellaVerbs.cs", VendorVerbs(LINUX_VERB)),
			Source("src/nettiller/Drivers/Acme/AcmeVerbs.cs", VendorVerbs("public static IDriversBuilder AddAcmeDrivers(this IDriversBuilder b) { _ = FeatureSeams.DRIVER; return b; }")),
			Source("src/nettiller/Drivers/Beta/BetaVerbs.cs", VendorVerbs("public static IDriversBuilder AddBetaDrivers(this IDriversBuilder b) { _ = FeatureSeams.DRIVER; return b; }")),
		];
		static string ProjectOf(string path) => path switch
		{
			_ when path.StartsWith("src/nettiller/Drivers/Linux/", StringComparison.Ordinal) => "src/nettiller/Drivers/Linux",
			_ when path.StartsWith("src/nettiller/Drivers/Acme/", StringComparison.Ordinal) => "src/nettiller/Drivers/Acme",
			_ when path.StartsWith("src/nettiller/Drivers/Beta/", StringComparison.Ordinal) => "src/nettiller/Drivers/Beta",
			_ => "src/nettiller/Drivers",
		};

		// Act
		IReadOnlyList<SourceViolation> forClash = Run(clashing, projectOf: ProjectOf);
		IReadOnlyList<SourceViolation> forDistinct = Run(distinct, projectOf: ProjectOf);

		// Assert
		SourceViolation violation = Assert.Single(forClash);
		Assert.Equal("src/nettiller/Drivers/UmbrellaVerbs.cs", violation.File);
		Assert.Equal(5, violation.Line);
		Assert.Equal("'AddLinuxDrivers' on IDriversBuilder is defined in more than one project (src/nettiller/Drivers, src/nettiller/Drivers/Linux): a host that references both cannot call it.", violation.Detail);
		Assert.Empty(forDistinct);
	}

	private static string VendorVerbs(string methods) => $"namespace Probe;\r\n\r\npublic static class Verbs\r\n{{\r\n\t{methods}\r\n}}\r\n";

	private static string Verbs(string methods) => $"namespace Probe; public static class Verbs {{ {methods} }}";

	private static CSharpSourceFile Source(string path, string text) => CSharpSourceFile.Parse(path, text);

	private static IReadOnlyList<SourceViolation> Run(CSharpSourceFile[] sources, IReadOnlyCollection<FeatureVerbAllowance>? allowances = null, Func<string, string>? projectOf = null)
	{
		FrozenSet<string> builders = FeatureVerbRules.FindBuilderInterfaces(sources);
		IReadOnlyList<FeatureVerb> verbs = FeatureVerbRules.CollectVerbs(sources, builders, projectOf ?? (static _ => "src/nettiller/Probe"));

		return FeatureVerbRules.Check(verbs, builders, _seamKinds, allowances ?? []);
	}

	private static List<CSharpSourceFile> LoadSources(string root) =>
	[
		.. RepositoryFiles.Enumerate(root, FeatureVerbRules.SCAN_ROOT)
			.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
			.Select(path => CSharpSourceFile.Load(root, path)),
	];

	private static string ProjectFolderOf(string[] projects, string path) =>
		projects.Where(project => path.StartsWith(project + "/", StringComparison.Ordinal)).OrderByDescending(static project => project.Length).FirstOrDefault() ?? path;
}
