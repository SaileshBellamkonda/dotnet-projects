// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Tests of the rule that each default group of the core records itself in the feature catalog: the apply step of a group reaches, through the verbs it calls, a call that records. A group that registers a service and records
/// nothing is allowed by name, with a reason. The probes prove that the rule fails on a group that records nothing and stays quiet on every way of recording.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class DefaultGroupRuleTests
{
	private const string GROUPS_PATH = "src/nettiller/Core/Features/DefaultGroups.cs";

	private const string GROUPS =
		"namespace Probe;\n\npublic static class DefaultGroups\n{\n\tinternal const string RECORDS = \"records-group\";\n\n\tinternal const string CHAINED = \"chained-group\";\n\n\tinternal const string SILENT = \"silent-group\";\n\n"
		+ "\tinternal static IReadOnlyList<DefaultGroup> Core { get; } =\n\t[\n"
		+ "\t\tnew(RECORDS, FeatureScope.Container, static builder => { FeatureOperations.Select(builder, \"owner\", \"seam\", \"key\", FeatureScope.Container); }),\n"
		+ "\t\tnew(CHAINED, FeatureScope.Domain, static builder => builder.ConfigureThing(static thing => thing.AddWidget())),\n"
		+ "\t\tnew(SILENT, FeatureScope.Domain, AddSilent, RemoveSilent),\n"
		+ "\t\tOther.Group,\n\t];\n\n"
		+ "\tinternal static void AddSilent(INetTillerBuilder builder) { builder.Services.TryAddSingleton<Thing>(); }\n}\n";

	private const string VERBS =
		"namespace Probe;\n\npublic static class Verbs\n{\n"
		+ "\tpublic static INetTillerBuilder ConfigureThing(this INetTillerBuilder builder, Action<IThing> configure) { configure(new Thing()); return builder; }\n"
		+ "\tpublic static IThing AddWidget(this IThing thing) { _ = thing.RecordFeature(\"seam\", \"widget\", FeatureAction.Added, FeatureScope.Container, \"owner\"); return thing; }\n"
		+ "\tpublic static IRules AddOtherRules(this IRules rules) { FeatureOperations.Add(rules, \"owner\", \"seam\", \"other\", FeatureScope.Container); return rules; }\n}\n"
		+ "public static class Other\n{\n\tinternal const string NAME = \"other-group\";\n\n"
		+ "\tinternal static DefaultGroup Group { get; } = new(NAME, FeatureScope.Container, static builder => _ = builder.ConfigureRules(static rules => rules.AddOtherRules()));\n}\n";

	/// <summary>
	/// Verifies how the groups are read: each entry of the list of the core, a creation or a reference to a property of another type, with the name resolved from the constant it gives, the line of the creation, and whether the
	/// apply step reaches a recording call, in the order of the list.
	/// </summary>
	[Fact]
	public void FindGroups_OnTheListOfTheCore_ReadsTheNameTheLineAndWhetherTheGroupRecords()
	{
		// Arrange
		CSharpSourceFile[] sources = [Source(GROUPS_PATH, GROUPS), Source("src/nettiller/Core/Verbs.cs", VERBS)];

		// Act
		IReadOnlyList<DefaultGroupInfo> groups = DefaultGroupRules.FindGroups(sources);

		// Assert
		Assert.Equal(
			[
				new DefaultGroupInfo("records-group", GROUPS_PATH, 13, true),
				new DefaultGroupInfo("chained-group", GROUPS_PATH, 14, true),
				new DefaultGroupInfo("silent-group", GROUPS_PATH, 15, false),
				new DefaultGroupInfo("other-group", "src/nettiller/Core/Verbs.cs", 13, true),
			],
			groups);
	}

	/// <summary>
	/// Verifies that a group that registers a service and records nothing is reported with its name, and that an allowance for it by name keeps it quiet.
	/// </summary>
	[Fact]
	public void Check_OnAGroupThatRecordsNothing_ReportsItUnlessItIsAllowed()
	{
		// Arrange
		CSharpSourceFile[] sources = [Source(GROUPS_PATH, GROUPS), Source("src/nettiller/Core/Verbs.cs", VERBS)];
		DefaultGroupAllowance[] allowances = [new("silent-group", "It registers a service of the library, which is not an item of a seam.")];

		// Act
		IReadOnlyList<SourceViolation> reported = DefaultGroupRules.Check(sources, []);
		IReadOnlyList<SourceViolation> allowed = DefaultGroupRules.Check(sources, allowances);

		// Assert
		SourceViolation violation = Assert.Single(reported);
		Assert.Equal("default-group", violation.Rule);
		Assert.Equal(GROUPS_PATH, violation.File);
		Assert.Equal(15, violation.Line);
		Assert.Contains("'silent-group' records nothing in the catalog", violation.Detail, StringComparison.Ordinal);
		Assert.Empty(allowed);
	}

	/// <summary>
	/// Verifies that an allowance that is no longer needed is reported: the group records itself now, or the group does not exist any more.
	/// </summary>
	[Fact]
	public void Check_OnAnAllowanceThatIsNoLongerNeeded_ReportsTheStaleEntry()
	{
		// Arrange
		CSharpSourceFile[] sources = [Source(GROUPS_PATH, GROUPS), Source("src/nettiller/Core/Verbs.cs", VERBS)];
		DefaultGroupAllowance[] allowances =
		[
			new("silent-group", "Still needed."),
			new("records-group", "It records now."),
			new("gone-group", "It does not exist."),
		];

		// Act
		IReadOnlyList<SourceViolation> violations = DefaultGroupRules.Check(sources, allowances);

		// Assert
		Assert.Equal(2, violations.Count);
		Assert.Contains("allowance for 'records-group' is not needed any more: the group records itself", violations[0].Detail, StringComparison.Ordinal);
		Assert.Contains("allowance for 'gone-group' is not needed any more: no default group has that name", violations[1].Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies each way that the apply step of a group can record: a call of the recording primitives of the feature operations or of the drivers, a call named for the record itself, a verb that does one of those, a method
	/// group, and a verb that reaches it through more verbs and through a verb that opens a scope.
	/// </summary>
	/// <param name="apply">The apply argument of the group.</param>
	/// <param name="helpers">The members that the apply step reaches, in the class of the groups.</param>
	[Theory]
	[InlineData("static builder => FeatureOperations.Select(builder, \"o\", \"s\", \"k\", FeatureScope.Container)", "")]
	[InlineData("static builder => FeatureOperations.SelectDefault(builder, \"o\", \"s\", \"k\", FeatureScope.Container)", "")]
	[InlineData("static builder => DriverOperations.AddExtension(builder, \"o\", \"p\", 1)", "")]
	[InlineData("static builder => builder.RecordFeature(\"s\", \"k\", FeatureAction.Added, FeatureScope.Container, \"o\")", "")]
	[InlineData("static builder => { builder.UseThing(); }", "internal static void UseThing(this INetTillerBuilder b) { FeatureOperations.Select(b, \"o\", \"s\", \"k\", FeatureScope.Container); }")]
	[InlineData("AddThing", "internal static void AddThing(INetTillerBuilder b) { FeatureOperations.Add(b, \"o\", \"s\", \"k\", FeatureScope.Container); }")]
	[InlineData("static builder => builder.AddOuter()", "internal static INetTillerBuilder AddOuter(this INetTillerBuilder b) => b.AddInner(); internal static INetTillerBuilder AddInner(this INetTillerBuilder b) { FeatureOperations.Add(b, \"o\", \"s\", \"k\", FeatureScope.Container); return b; }")]
	[InlineData("static builder => builder.ConfigureArea(static area => area.UseThing())", "internal static INetTillerBuilder ConfigureArea(this INetTillerBuilder b, Action<IArea> c) => b; internal static void UseThing(this IArea a) { FeatureOperations.Select(a, \"o\", \"s\", \"k\", FeatureScope.Container); }")]
	[InlineData("static builder => { builder.Services.AddSingleton<Thing>(); builder.UseThing(); }", "internal static void UseThing(this INetTillerBuilder b) { FeatureOperations.Select(b, \"o\", \"s\", \"k\", FeatureScope.Container); }")]
	[InlineData("static builder => builder.RemoveThing()", "internal static void RemoveThing(this INetTillerBuilder b) { FeatureOperations.Remove(b, \"o\", \"s\", \"k\", FeatureScope.Container); }")]
	[InlineData("static builder => builder.UpdateThing()", "internal static void UpdateThing(this INetTillerBuilder b) { FeatureOperations.Update(b, \"o\", \"s\", \"k\", FeatureScope.Container); }")]
	[InlineData("static builder => builder.SelectThing()", "internal static void SelectThing(this INetTillerBuilder b) { FeatureOperations.Select(b, \"o\", \"s\", \"k\", FeatureScope.Container); }")]
	[InlineData("static builder => RecordFeature(\"s\", \"k\", FeatureAction.Added, FeatureScope.Container, \"o\")", "")]
	public void Check_OnAnApplyStepThatReachesARecordingCall_ReportsNothing(string apply, string helpers)
	{
		// Arrange
		CSharpSourceFile[] sources = [Source(GROUPS_PATH, OneGroup(apply, helpers))];

		// Act
		IReadOnlyList<SourceViolation> violations = DefaultGroupRules.Check(sources, []);
		IReadOnlyList<DefaultGroupInfo> groups = DefaultGroupRules.FindGroups(sources);

		// Assert
		Assert.Empty(violations);
		Assert.True(Assert.Single(groups).Records);
	}

	/// <summary>
	/// Verifies each apply step that records nothing: a plain registration, a method group that registers, a verb that only registers, a call named exactly as a collection method (<c>Add</c>) that the rule does not follow even
	/// though a method of that name records elsewhere, a cycle of verbs that never reaches a record, and a recording primitive that is only named and not called.
	/// </summary>
	/// <param name="apply">The apply argument of the group.</param>
	/// <param name="helpers">The members that the apply step reaches, in the class of the groups.</param>
	[Theory]
	[InlineData("static builder => builder.Services.AddSingleton<Thing>()", "")]
	[InlineData("Register", "internal static void Register(INetTillerBuilder b) { b.Services.TryAddSingleton<Thing>(); }")]
	[InlineData("static builder => builder.AddQuiet()", "internal static INetTillerBuilder AddQuiet(this INetTillerBuilder b) { b.Services.AddSingleton<Thing>(); return b; }")]
	[InlineData("static builder => builder.Services.Add(descriptor)", "internal static void Add(this IServiceCollection services, object d) { FeatureOperations.Add(null!, \"o\", \"s\", \"k\", FeatureScope.Container); }")]
	[InlineData("static builder => builder.AddLoopA()", "internal static INetTillerBuilder AddLoopA(this INetTillerBuilder b) => b.AddLoopB(); internal static INetTillerBuilder AddLoopB(this INetTillerBuilder b) => b.AddLoopA();")]
	[InlineData("static builder => { _ = nameof(FeatureOperations.Add); string text = \"FeatureOperations.Select(builder)\"; }", "")]
	[InlineData("static builder => builder.UseMissing()", "")]
	public void Check_OnAnApplyStepThatRecordsNothing_ReportsTheGroup(string apply, string helpers)
	{
		// Arrange
		CSharpSourceFile[] sources = [Source(GROUPS_PATH, OneGroup(apply, helpers))];

		// Act
		IReadOnlyList<SourceViolation> violations = DefaultGroupRules.Check(sources, []);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Contains("'one-group' records nothing in the catalog", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a group the rule cannot read is reported and not skipped: an entry that is a call, a reference to a property that no source declares, and a creation without an apply step.
	/// </summary>
	/// <param name="entry">The entry of the list.</param>
	[Theory]
	[InlineData("MakeGroup()")]
	[InlineData("Missing.Group")]
	[InlineData("new(ONE)")]
	[InlineData("new(ONE, FeatureScope.Container)")]
	[InlineData("..Other.Groups")]
	public void Check_OnAnEntryThatCannotBeRead_ReportsIt(string entry)
	{
		// Arrange
		string source = $"namespace Probe;\n\npublic static class DefaultGroups\n{{\n\tinternal const string ONE = \"one-group\";\n\n\tinternal static IReadOnlyList<DefaultGroup> Core {{ get; }} =\n\t[\n\t\t{entry},\n\t];\n}}\n";

		// Act
		IReadOnlyList<SourceViolation> violations = DefaultGroupRules.Check([Source(GROUPS_PATH, source)], []);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Contains("cannot be read", violation.Detail, StringComparison.Ordinal);
		Assert.Equal(9, violation.Line);
	}

	/// <summary>
	/// Verifies that the arguments of a group are read by their names when they are named, in any order, and by their positions otherwise: a creation with all three named, with the name by position and the apply step by name, and
	/// with the apply step first.
	/// </summary>
	/// <param name="entry">The entry of the list.</param>
	[Theory]
	[InlineData("new(Apply: static b => FeatureOperations.Select(b, \"o\", \"s\", \"k\", FeatureScope.Container), Scope: FeatureScope.Container, Name: ONE)")]
	[InlineData("new(ONE, Scope: FeatureScope.Container, Apply: static b => FeatureOperations.Select(b, \"o\", \"s\", \"k\", FeatureScope.Container))")]
	[InlineData("new(Name: ONE, Scope: FeatureScope.Container, Apply: static b => FeatureOperations.Select(b, \"o\", \"s\", \"k\", FeatureScope.Container))")]
	public void FindGroups_OnNamedArguments_ReadsTheNameAndTheApplyStep(string entry)
	{
		// Arrange
		string source = $"namespace Probe;\n\npublic static class DefaultGroups\n{{\n\tinternal const string ONE = \"one-group\";\n\n\tinternal static IReadOnlyList<DefaultGroup> Core {{ get; }} =\n\t[\n\t\t{entry},\n\t];\n}}\n";

		// Act
		IReadOnlyList<DefaultGroupInfo> groups = DefaultGroupRules.FindGroups([Source(GROUPS_PATH, source)]);

		// Assert
		Assert.Equal([new DefaultGroupInfo("one-group", GROUPS_PATH, 9, true)], groups);
	}

	/// <summary>
	/// Verifies how the name of a group is read: a string literal is the name itself, and a constant is looked up in the type that holds the list before any other type, so a constant of the same name elsewhere does not stand in
	/// for it.
	/// </summary>
	[Fact]
	public void FindGroups_OnALiteralAndOnAConstantThatTwoTypesDeclare_ReadsTheNameOfTheHolder()
	{
		// Arrange
		string earlier = "namespace Probe;\n\npublic static class Earlier\n{\n\tinternal const string ONE = \"wrong-group\";\n}\n";
		string literal = "namespace Probe;\n\npublic static class DefaultGroups\n{\n\tinternal const string ONE = \"one-group\";\n\n\tinternal static IReadOnlyList<DefaultGroup> Core { get; } =\n\t[\n\t\tnew(\"literal-group\", FeatureScope.Container, static b => FeatureOperations.Select(b, \"o\", \"s\", \"k\", FeatureScope.Container)),\n\t\tnew(ONE, FeatureScope.Container, static b => FeatureOperations.Select(b, \"o\", \"s\", \"k\", FeatureScope.Container)),\n\t];\n}\n";

		// Act
		IReadOnlyList<DefaultGroupInfo> groups = DefaultGroupRules.FindGroups([Source("src/nettiller/Core/Earlier.cs", earlier), Source(GROUPS_PATH, literal)]);

		// Assert
		Assert.Equal(["literal-group", "one-group"], groups.Select(static group => group.Name));
	}

	/// <summary>
	/// Verifies each form that the list of groups may take: an implicitly typed array, an array with its type, and a collection with an initializer (the collection expression is the form of the other probes).
	/// </summary>
	/// <param name="list">The initializer of the list.</param>
	[Theory]
	[InlineData("new[] { new DefaultGroup(ONE, FeatureScope.Container, static b => FeatureOperations.Select(b, \"o\", \"s\", \"k\", FeatureScope.Container)) }")]
	[InlineData("new DefaultGroup[] { new(ONE, FeatureScope.Container, static b => FeatureOperations.Select(b, \"o\", \"s\", \"k\", FeatureScope.Container)) }")]
	[InlineData("new List<DefaultGroup> { new(ONE, FeatureScope.Container, static b => FeatureOperations.Select(b, \"o\", \"s\", \"k\", FeatureScope.Container)) }")]
	public void FindGroups_OnTheFormsOfTheList_ReadsTheGroup(string list)
	{
		// Arrange
		string source = $"namespace Probe;\n\npublic static class DefaultGroups\n{{\n\tinternal const string ONE = \"one-group\";\n\n\tinternal static IReadOnlyList<DefaultGroup> Core {{ get; }} = {list};\n}}\n";

		// Act
		IReadOnlyList<DefaultGroupInfo> groups = DefaultGroupRules.FindGroups([Source(GROUPS_PATH, source)]);

		// Assert
		Assert.Equal([("one-group", true)], groups.Select(static group => (group.Name, group.Records)));
	}

	/// <summary>
	/// Verifies that an entry that names a static field or a property by its bare name is read through the creation that the field or the property holds.
	/// </summary>
	[Fact]
	public void FindGroups_OnEntriesThatNameAFieldOrAProperty_ReadsThemThroughTheirCreation()
	{
		// Arrange
		string source = "namespace Probe;\n\npublic static class DefaultGroups\n{\n\tprivate static readonly DefaultGroup _fieldGroup = new(\"field-group\", FeatureScope.Container, static b => FeatureOperations.Select(b, \"o\", \"s\", \"k\", FeatureScope.Container));\n\n"
			+ "\tinternal static DefaultGroup PropertyGroup { get; } = new(\"property-group\", FeatureScope.Container, static b => b.Services.AddSingleton<Thing>());\n\n"
			+ "\tinternal static IReadOnlyList<DefaultGroup> Core { get; } =\n\t[\n\t\t_fieldGroup,\n\t\tPropertyGroup,\n\t];\n}\n";

		// Act
		IReadOnlyList<DefaultGroupInfo> groups = DefaultGroupRules.FindGroups([Source(GROUPS_PATH, source)]);

		// Assert
		Assert.Equal([("field-group", 5, true), ("property-group", 7, false)], groups.Select(static group => (group.Name, group.Line, group.Records)));
	}

	/// <summary>
	/// Verifies that a tree without the list of default groups, or with an empty one, is a finding and not a pass.
	/// </summary>
	/// <param name="source">The source of the probe.</param>
	[Theory]
	[InlineData("namespace Probe; public static class Other { }")]
	[InlineData("namespace Probe; public static class DefaultGroups { internal static IReadOnlyList<DefaultGroup> Core { get; } = []; }")]
	[InlineData("namespace Probe; public static class DefaultGroups { internal static IReadOnlyList<DefaultGroup> Other { get; } = [new(\"x\", FeatureScope.Container, static b => { })]; }")]
	public void Check_OnSourcesWithoutDefaultGroups_ReportsThatTheListWasNotFound(string source)
	{
		// Arrange
		CSharpSourceFile file = Source(GROUPS_PATH, source);

		// Act
		IReadOnlyList<SourceViolation> violations = DefaultGroupRules.Check([file], []);

		// Assert
		Assert.Contains("list of default groups was not found or holds no group", Assert.Single(violations).Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies, on the tree, that every default group of the core records itself in the catalog except the one that is allowed by name, and that the rule reads the groups that exist: the six groups of the core, by name and in
	/// the order of the list, with only the fleet runner recording nothing.
	/// </summary>
	[Fact]
	public void DefaultGroups_OnTheTree_ShouldRecordThemselvesInTheCatalog()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<CSharpSourceFile> files =
		[
			.. RepositoryFiles.Enumerate(root, DefaultGroupRules.SCAN_ROOT)
				.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
				.Select(path => CSharpSourceFile.Load(root, path)),
		];

		// Act
		IReadOnlyList<DefaultGroupInfo> groups = DefaultGroupRules.FindGroups(files);
		IReadOnlyList<SourceViolation> violations = DefaultGroupRules.Check(files, DefaultGroupRules.Unrecorded);

		// Assert
		Assert.Equal(
			[("signature-detector", true), ("in-process-leases", true), ("file-transcript-sink", true), ("fleet-runner", false), ("built-in-volatile-line-rules", true), ("built-in-redaction-rules", true)],
			groups.Select(static group => (group.Name, group.Records)));
		Assert.Equal(["fleet-runner"], DefaultGroupRules.Unrecorded.Select(static allowance => allowance.Group));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Default groups of the core that record nothing in the catalog", [.. violations.Select(static violation => violation.ToString())]));
	}

	// A list of one group named one-group whose apply step is the given argument, with the given members in the class that holds the list.
	private static string OneGroup(string apply, string helpers) =>
		$"namespace Probe;\n\npublic static class DefaultGroups\n{{\n\tinternal const string ONE = \"one-group\";\n\n\tinternal static IReadOnlyList<DefaultGroup> Core {{ get; }} =\n\t[\n\t\tnew(ONE, FeatureScope.Container, {apply}),\n\t];\n\n\t{helpers}\n}}\n";

	private static CSharpSourceFile Source(string path, string text) => CSharpSourceFile.Parse(path, text);
}
