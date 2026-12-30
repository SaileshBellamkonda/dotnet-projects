// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// A file that is allowed to use reflection.
/// </summary>
/// <param name="Path">The repository-relative path of the file.</param>
/// <param name="Reason">Why the file needs reflection.</param>
internal sealed record ReflectionAllowance(string Path, string Reason);

/// <summary>
/// The reflection rule: the NetTiller libraries, the text-extraction engine and the Lode libraries without web, HTTP, schema
/// or generator concerns are trim- and NativeAOT-clean, so they discover nothing by reflection.
/// </summary>
/// <remarks>
/// <para>
/// Banned in <c>src/nettiller/Core</c>, <c>src/nettiller/Drivers</c> (the umbrella package of the device drivers and the vendor driver projects), <c>src/nettiller/Governance/Approval</c>, <c>src/nettiller/Governance/AuditChain</c>, <c>src/nettiller/Governance/DenyLists</c>, <c>src/nettiller/Governance/PolicyEngine</c>, <c>src/nettiller/Health</c>, <c>src/nettiller/Inventory</c>, <c>src/nettiller/Leasing</c>, <c>src/nettiller/Management</c>, <c>src/nettiller/Profiles</c>,
/// <c>src/nettiller/Protocol</c>, <c>src/nettiller/Resilience</c>, <c>src/nettiller/Testing</c>, <c>src/foundation/TextExtract</c> and <c>src/foundation/Lode</c>
/// (without the folders of <see cref="ExcludedFolders"/>):
/// <c>System.Reflection</c> (as a <c>using</c>, a qualified name or a project-level global using, and its member types,
/// which the shared build props also import implicitly), <c>Activator.CreateInstance</c>, <c>ActivatorUtilities</c>,
/// <c>Type.GetType</c>, <c>MakeGenericType</c> and <c>MakeGenericMethod</c>, <c>Assembly.Load*</c>,
/// <c>AssemblyLoadContext</c> and <c>AppDomain</c> (plugin loading), <c>dynamic</c>, expression trees and
/// <c>Expression.Compile</c>, <c>Reflection.Emit</c>, member lookup by name on a type (<c>GetMethod</c>,
/// <c>typeof(...).GetProperty</c> and the like) and <c>DynamicInvoke</c>. <c>x.GetType()</c> is allowed, and so is
/// <c>JsonElement.GetProperty</c>, which is not reflection. The template package <c>NetTiller.Templates.TextExtract</c>
/// is outside the scanned folders; its engine <c>TextExtract</c> is scanned.
/// </para>
/// <para>
/// The scan reads code only; comments, documentation and string literals are blanked first. Not covered because no syntax
/// pattern can see it: reflection-based serializer calls without a source-generated context, and implicit reflection inside
/// library calls. The analyzers and the native-AOT smoke publish cover those.
/// </para>
/// <para>
/// The calls that read the manifest resources of an assembly (<c>GetManifestResourceStream</c>, <c>GetManifestResourceNames</c> and <c>GetManifestResourceInfo</c>, called or used as a method group) are banned as well, in the vendor folders like everywhere
/// else, so that the scanned libraries read embedded template files in one place: the allow-listed <c>src/nettiller/Core/Parsing/EmbeddedTemplateSource.cs</c>, to which a vendor passes its assembly. The template-parsing projects, which the scan leaves out, read their own resources.
/// </para>
/// <para>
/// Below each root, the folders that hold the project of an engine-facing layer of a pack (a project with a <c>Workflow</c> or <c>DTFx</c> name segment, for example
/// <c>src/nettiller/Protocol/&lt;X&gt;/Workflow/Steps</c>) are not scanned, with everything below them: those layers read the attributes of the engine's contracts and are neither trim- nor AOT-checked by this rule. A plain source
/// folder that happens to be named <c>Workflow</c> or <c>DTFx</c> holds no such project and stays scanned.
/// </para>
/// <para>
/// <see cref="RequiredRoots"/> must each hold scanned files, so that a moved folder cannot make the rule pass on an empty
/// set (<see cref="FindEmptyRequiredRoots(IReadOnlyCollection{string})"/>). <see cref="OptionalRoots"/> may not exist yet and are skipped silently while
/// they do not. The folder of the drivers (<see cref="DRIVERS_ROOT"/>) is a required root now that the first vendor driver project is in it (<c>DRIVERS_ROOT_REQUIRED</c> is <see langword="true"/>), and a root of either kind is scanned whenever it exists. <see cref="FindVendorsWithoutScannedSource"/> makes a vendor driver project that no scanned file lies in a finding.
/// </para>
/// </remarks>
internal static partial class ReflectionRules
{
	/// <summary>
	/// The name that findings of this rule start with; the id of the pattern that matched follows it.
	/// </summary>
	public const string RULE = "reflection";

	/// <summary>
	/// The rule name of the findings about the allow-list itself, to tell them from the findings about source code.
	/// </summary>
	private const string ALLOW_LIST_RULE = RULE + " allow-list";

	/// <summary>
	/// The folder of the umbrella package of the device drivers and of the vendor driver projects. It is scanned whenever it exists; it is a required root only when <c>DRIVERS_ROOT_REQUIRED</c> is <see langword="true"/>.
	/// </summary>
	public const string DRIVERS_ROOT = "src/nettiller/Drivers";

	/// <summary>
	/// Whether <see cref="DRIVERS_ROOT"/> must yield at least one C# file. It is <see langword="true"/> now that a vendor driver project is in the folder; <see langword="false"/> would make the folder an optional root again.
	/// </summary>
	private const bool DRIVERS_ROOT_REQUIRED = true;

	/// <summary>
	/// The folders that the rule scans and that must each yield at least one C# file. A folder covers everything below it.
	/// </summary>
	public static readonly ImmutableArray<string> RequiredRoots = RequiredRootsFor(DRIVERS_ROOT_REQUIRED);

	/// <summary>
	/// The folders that the rule scans when they exist. The text-extraction engine may not be part of the tree yet; a missing
	/// folder here is skipped without a finding, and its files are scanned as soon as the folder appears.
	/// </summary>
	public static readonly ImmutableArray<string> OptionalRoots = OptionalRootsFor(DRIVERS_ROOT_REQUIRED);

	/// <summary>
	/// Gets the required roots for one state of the drivers folder.
	/// </summary>
	/// <param name="driversRootRequired">Whether <see cref="DRIVERS_ROOT"/> must yield a file.</param>
	/// <returns>The roots of the NetTiller libraries that must each yield a file, with <see cref="DRIVERS_ROOT"/> among them when <paramref name="driversRootRequired"/> is <see langword="true"/>.</returns>
	public static ImmutableArray<string> RequiredRootsFor(bool driversRootRequired) =>
		["src/nettiller/Core", "src/nettiller/Governance/Approval", "src/nettiller/Governance/AuditChain", "src/nettiller/Governance/DenyLists", "src/nettiller/Governance/PolicyEngine", "src/nettiller/Health", "src/nettiller/Inventory", "src/nettiller/Leasing", "src/nettiller/Management", "src/nettiller/Profiles", "src/nettiller/Protocol", "src/nettiller/Resilience", "src/nettiller/Testing", .. driversRootRequired ? new[] { DRIVERS_ROOT } : []];

	/// <summary>
	/// Gets the optional roots for one state of the drivers folder.
	/// </summary>
	/// <param name="driversRootRequired">Whether <see cref="DRIVERS_ROOT"/> must yield a file.</param>
	/// <returns>The text-extraction engine and the Lode folder, with <see cref="DRIVERS_ROOT"/> among the roots when <paramref name="driversRootRequired"/> is <see langword="false"/>.</returns>
	public static ImmutableArray<string> OptionalRootsFor(bool driversRootRequired) =>
		["src/foundation/TextExtract", "src/foundation/Lode", .. driversRootRequired ? [] : new[] { DRIVERS_ROOT }];

	/// <summary>
	/// The folders below a root that the rule leaves out: the nested Lode projects that are not part of the core, namely the
	/// source generator, the schema package and the web and HTTP integrations.
	/// </summary>
	public static readonly ImmutableArray<string> ExcludedFolders =
		["src/foundation/Lode/Generators", "src/foundation/Lode/AspNetCore", "src/foundation/Lode/Http", "src/foundation/Lode/Schema"];

	/// <summary>
	/// The files that may use a banned construct: the one reader of embedded resources. Each entry needs a reason, and its file must exist and still use a banned construct.
	/// </summary>
	public static readonly ImmutableArray<ReflectionAllowance> Allowances =
	[
		new("src/nettiller/Core/Parsing/EmbeddedTemplateSource.cs", "The one reader of embedded resources in the scanned NetTiller libraries: a vendor passes its assembly to it and calls no resource API itself (the template-parsing projects, which the scan leaves out, read their own resources). The resource calls carry no trimming or native-AOT annotation."),
	];

	/// <summary>
	/// Gets the forbidden constructs.
	/// </summary>
	public static IReadOnlyList<BannedPattern> Patterns { get; } =
	[
		new("system-reflection-using", UsingReflection(), "System.Reflection is imported; NetTiller discovers nothing by reflection"),
		new("system-reflection-name", QualifiedReflection(), "a fully qualified System.Reflection name"),
		new("reflection-type", ReflectionTypes(), "a System.Reflection type (the shared build props import the namespace implicitly)"),
		new("activator", ActivatorCreateInstance(), "Activator.CreateInstance creates a type by reflection; use a factory or a source generator"),
		new("activator-utilities", ActivatorUtilitiesUse(), "ActivatorUtilities builds objects by reflection and is not trim-safe"),
		new("type-gettype", TypeGetType(), "Type.GetType resolves a type by name at run time"),
		new("make-generic", MakeGeneric(), "MakeGenericType/MakeGenericMethod instantiate generics at run time, which AOT cannot do"),
		new("assembly-load", AssemblyLoad(), "Assembly.Load* loads code at run time; the opt-in dynamic plugin loader is the only exemption"),
		new("assembly-load-context", LoadContext(), "AssemblyLoadContext loads code at run time; the opt-in dynamic plugin loader is the only exemption"),
		new("appdomain", AppDomainUse(), "AppDomain is for plugin loading and assembly discovery; use AppContext.BaseDirectory"),
		new("dynamic", DynamicKeyword(), "dynamic binds by reflection"),
		new("expression-trees", ExpressionTrees(), "expression trees are compiled or interpreted at run time"),
		new("expression-compile", ExpressionCompile(), "Expression.Compile emits code at run time"),
		new("reflection-emit", ReflectionEmit(), "Reflection.Emit generates code at run time"),
		new("member-lookup", MemberLookup(), "looks up members of a type by name at run time"),
		new("type-member-lookup", TypeMemberLookup(), "looks up a member of a type by name at run time"),
		new("delegate-invoke", DelegateInvoke(), "late-bound delegate creation or invocation"),
		new("manifest-resource", ManifestResource(), "reads the manifest resources of an assembly; the scanned libraries read embedded template files through EmbeddedTemplateSource only"),
	];

	/// <summary>
	/// Selects the files that the rule scans from a list of tracked files.
	/// </summary>
	/// <param name="trackedPaths">The repository-relative paths (forward slashes), project files included.</param>
	/// <returns>
	/// The paths that lie below a scanned root, below no folder of <see cref="ExcludedFolders"/> and below no folder that holds the project file of an engine-facing layer (a project whose name has a <c>Workflow</c> or <c>DTFx</c> segment) between the root and the file, in the
	/// order given. The root folders are matched as whole folders, so <c>src/nettiller/CoreLike</c> is not below <c>src/nettiller/Core</c>.
	/// </returns>
	public static IReadOnlyList<string> SelectScanned(IEnumerable<string> trackedPaths)
	{
		ArgumentNullException.ThrowIfNull(trackedPaths);

		string[] paths = [.. trackedPaths];
		HashSet<string> engineFolders = new(
			paths
				.Where(static path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) && NetTillerStandaloneRules.HasEngineSegment(Path.GetFileNameWithoutExtension(path)))
				.Select(static path => path[..path.LastIndexOf('/')]),
			StringComparer.Ordinal);

		return [.. paths.Where(path => IsScanned(path, engineFolders))];
	}

	private static bool IsScanned(string path, HashSet<string> engineFolders)
	{
		if (ExcludedFolders.Any(folder => path.StartsWith(folder + "/", StringComparison.Ordinal)))
		{
			return false;
		}

		foreach (string root in RequiredRoots.Concat(OptionalRoots))
		{
			if (!path.StartsWith(root + "/", StringComparison.Ordinal))
			{
				continue;
			}

			string[] folders = path.Split('/')[..^1];

			for (int depth = root.Split('/').Length + 1; depth <= folders.Length; depth++)
			{
				if (engineFolders.Contains(string.Join('/', folders[..depth])))
				{
					return false;
				}
			}

			return true;
		}

		return false;
	}

	/// <summary>
	/// Scans one C# file, unless it is allow-listed.
	/// </summary>
	/// <param name="file">The parsed file.</param>
	/// <param name="allowances">The files that may use reflection.</param>
	/// <returns>One finding per occurrence.</returns>
	public static IReadOnlyList<SourceViolation> ScanSource(CSharpSourceFile file, IReadOnlyList<ReflectionAllowance> allowances)
	{
		ArgumentNullException.ThrowIfNull(file);
		ArgumentNullException.ThrowIfNull(allowances);

		return allowances.Any(allowance => string.Equals(allowance.Path, file.RelativePath, StringComparison.Ordinal))
			? []
			: SourcePatternRules.Scan(file, Patterns, RULE);
	}

	/// <summary>
	/// Scans the text of a project file or props file for a project-level global using of a reflection namespace.
	/// </summary>
	/// <param name="path">The repository-relative path.</param>
	/// <param name="text">The file text.</param>
	/// <returns>One finding per global using.</returns>
	public static IReadOnlyList<SourceViolation> ScanProjectFile(string path, string text)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		ArgumentNullException.ThrowIfNull(text);

		return
		[
			.. GlobalReflectionUsing().Matches(text)
				.Select(match => new SourceViolation(
					path,
					text.AsSpan(0, match.Index).Count('\n') + 1,
					$"{RULE} global-using",
					$"'{match.Value}' imports a reflection namespace into every file of the project")),
		];
	}

	/// <summary>
	/// Lists the required roots below which no scanned file lies.
	/// </summary>
	/// <param name="scannedPaths">The repository-relative paths of the files that the scan found.</param>
	/// <returns>One finding per required root without a file; empty when every required root holds at least one.</returns>
	public static IReadOnlyList<SourceViolation> FindEmptyRequiredRoots(IReadOnlyCollection<string> scannedPaths) =>
		FindEmptyRequiredRoots(scannedPaths, RequiredRoots);

	/// <summary>
	/// Lists the given roots below which no scanned file lies.
	/// </summary>
	/// <param name="scannedPaths">The repository-relative paths of the files that the scan found.</param>
	/// <param name="requiredRoots">The roots that must each hold a scanned file; <see cref="RequiredRootsFor"/> gives them for one state of the drivers folder.</param>
	/// <returns>One finding per root without a file, in the order of <paramref name="requiredRoots"/>; empty when every root holds at least one.</returns>
	public static IReadOnlyList<SourceViolation> FindEmptyRequiredRoots(IReadOnlyCollection<string> scannedPaths, IEnumerable<string> requiredRoots)
	{
		ArgumentNullException.ThrowIfNull(scannedPaths);
		ArgumentNullException.ThrowIfNull(requiredRoots);

		return
		[
			.. requiredRoots
				.Where(root => !scannedPaths.Any(path => path.StartsWith(root + "/", StringComparison.Ordinal)))
				.Select(root => new SourceViolation(root, 0, $"{RULE} scope", "no C# file was scanned below this folder, so the rule would pass on an empty set")),
		];
	}

	/// <summary>
	/// Finds the vendor driver projects that no scanned file lies in: a vendor whose project folder holds no file that the scan takes, so that a vendor project that moved out of the scanned folders, or whose sources all lie below a folder that the scan skips, cannot escape the rule.
	/// </summary>
	/// <param name="vendors">The vendor driver projects, from <see cref="VendorDriverRules.FindVendors"/>.</param>
	/// <param name="scannedFiles">The repository-relative paths of the C# files that the scan takes.</param>
	/// <returns>The names of the vendors without a scanned file, in the order of <paramref name="vendors"/>; empty when every vendor has one.</returns>
	/// <remarks>
	/// The question is the one of the banned-API scan, so the answer comes from <see cref="BannedApiRules.FindVendorsWithoutScannedSource"/>: the folder of a vendor is the folder of its project file, matched as a whole folder.
	/// </remarks>
	public static IReadOnlyList<string> FindVendorsWithoutScannedSource(IEnumerable<ProjectNode> vendors, IReadOnlyCollection<string> scannedFiles)
	{
		return BannedApiRules.FindVendorsWithoutScannedSource(vendors, scannedFiles);
	}

	/// <summary>
	/// Checks the allow-list itself: each entry needs a reason, and each listed file must exist and still use reflection, so an
	/// entry cannot outlive the need for it.
	/// </summary>
	/// <param name="allowances">The allow-list.</param>
	/// <param name="scanned">The files of the scan, by repository-relative path.</param>
	/// <returns>One finding per malformed or stale entry.</returns>
	public static IReadOnlyList<SourceViolation> CheckAllowances(IReadOnlyList<ReflectionAllowance> allowances, IReadOnlyDictionary<string, CSharpSourceFile> scanned)
	{
		ArgumentNullException.ThrowIfNull(allowances);
		ArgumentNullException.ThrowIfNull(scanned);

		List<SourceViolation> violations = [];

		foreach (ReflectionAllowance allowance in allowances)
		{
			if (string.IsNullOrWhiteSpace(allowance.Reason))
			{
				violations.Add(new SourceViolation(allowance.Path, 0, ALLOW_LIST_RULE, "an entry needs a reason"));
			}

			if (!scanned.TryGetValue(allowance.Path, out CSharpSourceFile? file))
			{
				violations.Add(new SourceViolation(allowance.Path, 0, ALLOW_LIST_RULE, "the listed file does not exist; remove the entry"));
			}
			else if (SourcePatternRules.Scan(file, Patterns, RULE).Count == 0)
			{
				violations.Add(new SourceViolation(allowance.Path, 0, ALLOW_LIST_RULE, "the listed file no longer uses reflection; remove the entry"));
			}
		}

		return violations;
	}

	/// <summary>
	/// Matches a <c>using</c> directive, plain, static or global, of <c>System.Reflection</c> or a namespace below it.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\busing\s+(?:static\s+)?(?:global\s*::\s*)?System\s*\.\s*Reflection\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex UsingReflection();

	/// <summary>
	/// Matches a fully qualified name below <c>System.Reflection</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bSystem\s*\.\s*Reflection\s*\.", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex QualifiedReflection();

	/// <summary>
	/// Matches the member types of <c>System.Reflection</c> by their simple names.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\b(?:MethodInfo|PropertyInfo|FieldInfo|MemberInfo|ConstructorInfo|ParameterInfo|EventInfo|BindingFlags|MethodBase|TypeInfo|CustomAttributeData|ICustomAttributeProvider)\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex ReflectionTypes();

	/// <summary>
	/// Matches a call of <c>Activator.CreateInstance</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bActivator\s*\.\s*CreateInstance\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex ActivatorCreateInstance();

	/// <summary>
	/// Matches any mention of <c>ActivatorUtilities</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bActivatorUtilities\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex ActivatorUtilitiesUse();

	/// <summary>
	/// Matches a call of the static <c>Type.GetType</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bType\s*\.\s*GetType\s*\(", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex TypeGetType();

	/// <summary>
	/// Matches a call of <c>MakeGenericType</c> or <c>MakeGenericMethod</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\.\s*MakeGeneric(?:Type|Method)\s*\(", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex MakeGeneric();

	/// <summary>
	/// Matches a call of <c>Assembly.Load</c>, <c>Assembly.LoadFrom</c>, <c>Assembly.LoadFile</c> and the related loaders.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bAssembly\s*\.\s*(?:Load\w*|ReflectionOnlyLoad\w*|UnsafeLoadFrom)\s*\(", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex AssemblyLoad();

	/// <summary>
	/// Matches any mention of <c>AssemblyLoadContext</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bAssemblyLoadContext\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex LoadContext();

	/// <summary>
	/// Matches any mention of <c>AppDomain</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bAppDomain\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex AppDomainUse();

	/// <summary>
	/// Matches the <c>dynamic</c> keyword.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bdynamic\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex DynamicKeyword();

	/// <summary>
	/// Matches the use of expression trees: the namespace, <c>Expression&lt;T&gt;</c>, <c>LambdaExpression</c> and the factory methods.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bSystem\s*\.\s*Linq\s*\.\s*Expressions\b|\bExpression\s*<|\bLambdaExpression\b|\bExpression\s*\.\s*(?:Lambda|Call|Property|Field|Constant|Parameter|New|Block|Assign|Convert)\s*[(<]", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex ExpressionTrees();

	/// <summary>
	/// Matches a call of <c>Compile()</c>, which turns an expression tree into a delegate.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\.\s*Compile\s*\(\s*(?:true|false)?\s*\)", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex ExpressionCompile();

	/// <summary>
	/// Matches the types that emit code at run time.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\b(?:DynamicMethod|ILGenerator|AssemblyBuilder|TypeBuilder|ModuleBuilder|MethodBuilder)\b|\bReflection\s*\.\s*Emit\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex ReflectionEmit();

	/// <summary>
	/// Matches the calls that list or look up the members, attributes or interfaces of a type.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\.\s*(?:GetMethods?|GetFields?|GetMembers?|GetConstructors?|GetEvents?|GetNestedTypes?|GetProperties|GetInterfaces?|GetCustomAttributes?(?:Data)?|GetTypes|GetExportedTypes|GetGenericArguments|GetGenericTypeDefinition)\s*(?:<[^>()]*>\s*)?\(", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex MemberLookup();

	/// <summary>
	/// Matches <c>GetProperty</c> or <c>GetInterface</c> called directly on a <c>typeof</c> expression or on <c>GetType()</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"(?:\btypeof\s*\([^()]*(?:\([^()]*\)[^()]*)*\)|\bGetType\s*\(\s*\))\s*\.\s*(?:GetProperty|GetInterface)\s*\(", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex TypeMemberLookup();

	/// <summary>
	/// Matches late-bound delegate invocation and creation.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\.\s*DynamicInvoke\s*\(|\bDelegate\s*\.\s*CreateDelegate\b|\.\s*CreateDelegate\s*\(", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex DelegateInvoke();

	/// <summary>
	/// Matches a call of <c>GetManifestResourceStream</c>, <c>GetManifestResourceNames</c> or <c>GetManifestResourceInfo</c>, and a reference to one of them without a call (a method group). A longer name such as <c>GetManifestResourceStreamAsync</c> and a name
	/// that only ends like one do not match.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\.\s*GetManifestResource(?:Stream|Names|Info)\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex ManifestResource();

	/// <summary>
	/// Matches a <c>Using</c> item of a project file that imports <c>System.Reflection</c> or <c>System.Linq.Expressions</c> for every file of the project.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"<Using\s+Include\s*=\s*""System\.(?:Reflection|Linq\.Expressions)[^""]*""", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex GlobalReflectionUsing();
}
