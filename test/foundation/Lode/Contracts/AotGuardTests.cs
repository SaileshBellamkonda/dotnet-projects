// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Xml.Linq;

namespace GoldBull.Lode.Contracts;

/// <summary>
/// Guards for the packaging and trimming promises of the Lode core library.
/// </summary>
/// <remarks>
/// <para>
/// The assembly references nothing outside the base class library (no package, no other product), uses no reflection,
/// expression trees or serializers (System.Text.Json included), is marked trimmable and AOT-compatible, demands nothing
/// unreferenced of its callers, and keeps no static mutable state. A publish with ahead-of-time compilation is the real
/// check; these tests catch the regressions that would break it.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AotGuardTests
{
	private static readonly Assembly _assembly = typeof(LodeDiagnosticSeverity).Assembly;

	private static readonly string[] _forbiddenNamespaces =
	[
		"System.Reflection.Emit",
		"System.Linq.Expressions",
		"System.Text.Json",
		"System.Xml",
		"System.Runtime.Serialization",
		"System.Runtime.Loader",
		"System.CodeDom",
	];

	private static string? FrameworkDirectory => Path.GetDirectoryName(typeof(object).Assembly.Location);

	private static string? LocationOf(AssemblyName name)
	{
		try
		{
			return Assembly.Load(name).Location;
		}
		catch (FileNotFoundException)
		{
			return null;
		}
	}

	private static bool IsBaseClassLibrary(AssemblyName name)
	{
		string? simple = name.Name;
		return simple is not null
			&& (simple.StartsWith("System", StringComparison.Ordinal) || simple is "netstandard" or "mscorlib" or "WindowsBase");
	}

	private static List<T> ReadMetadata<T>(Func<MetadataReader, IEnumerable<T>> select)
	{
		using FileStream stream = File.OpenRead(_assembly.Location);
		using PEReader peReader = new(stream);
		return [.. select(peReader.GetMetadataReader())];
	}

	private static List<(string Namespace, string Name, string Scope)> TypeReferences()
		=> ReadMetadata(static metadata => metadata.TypeReferences.Select(handle => Describe(metadata, metadata.GetTypeReference(handle))));

	private static (string Namespace, string Name, string Scope) Describe(MetadataReader metadata, TypeReference reference)
	{
		string assemblyName = reference.ResolutionScope.Kind == HandleKind.AssemblyReference
			? metadata.GetString(metadata.GetAssemblyReference((AssemblyReferenceHandle)reference.ResolutionScope).Name)
			: string.Empty;
		return (metadata.GetString(reference.Namespace), metadata.GetString(reference.Name), assemblyName);
	}

	/// <summary>The members that are referenced on a type of another assembly or module.</summary>
	private static IEnumerable<((string Namespace, string Name, string Scope) Parent, string Name)> MemberReferencesOf(MetadataReader metadata)
	{
		foreach (MemberReferenceHandle handle in metadata.MemberReferences)
		{
			MemberReference reference = metadata.GetMemberReference(handle);
			if (reference.Parent.Kind == HandleKind.TypeReference)
			{
				TypeReference parent = metadata.GetTypeReference((TypeReferenceHandle)reference.Parent);
				yield return (Describe(metadata, parent), metadata.GetString(reference.Name));
			}
		}
	}

	private static List<(string Parent, string Name)> MemberReferences()
		=> ReadMetadata(static metadata => MemberReferencesOf(metadata)
			.Select(static reference => (reference.Parent.Namespace + "." + reference.Parent.Name, reference.Name)));

	private static List<string> NonBaseClassLibraryMembers()
		=> ReadMetadata(static metadata => MemberReferencesOf(metadata)
			.Where(static reference => reference.Parent.Scope.Length > 0
				&& !reference.Parent.Scope.StartsWith("System", StringComparison.Ordinal)
				&& reference.Parent.Scope is not ("netstandard" or "mscorlib"))
			.Select(static reference => reference.Parent.Scope + ": " + reference.Parent.Namespace + "." + reference.Parent.Name + "." + reference.Name));

	private static string? FindProjectFile()
	{
		for (string? directory = AppContext.BaseDirectory; directory is not null; directory = Path.GetDirectoryName(directory))
		{
			string candidate = Path.Combine(directory, "src", "foundation", "Lode", "Lode.csproj");
			if (File.Exists(candidate))
			{
				return candidate;
			}
		}

		return null;
	}

	private static List<string> DeclaredDependencies(JsonElement manifest)
	{
		string prefix = _assembly.GetName().Name + "/";
		return
		[
			.. manifest.GetProperty("targets").EnumerateObject()
				.SelectMany(static target => target.Value.EnumerateObject())
				.Where(library => library.Name.StartsWith(prefix, StringComparison.Ordinal))
				.SelectMany(static library => library.Value.TryGetProperty("dependencies", out JsonElement declared)
					? declared.EnumerateObject().Select(static property => property.Name)
					: []),
		];
	}

	private static IEnumerable<string> DemandingMembers(Type type)
	{
		const BindingFlags allMembers = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
		string typeName = type.FullName ?? type.Name;
		IEnumerable<string> members = type.GetMembers(allMembers).Where(HasDemand).Select(member => typeName + "." + member.Name);
		return HasDemand(type) ? members.Prepend(typeName) : members;
	}

	// The code coverage tool adds tracker types with mutable static fields to an instrumented assembly; they are not part of the library.
	private static bool IsLibraryType(Type type)
		=> !type.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false)
			&& !(type.FullName?.StartsWith("Microsoft.CodeCoverage.", StringComparison.Ordinal) ?? false);

	private static bool IsMutableState(FieldInfo field)
	{
		bool concurrent = field.FieldType.IsGenericType
			&& (field.FieldType.GetGenericTypeDefinition().FullName?.StartsWith("System.Collections.Concurrent.", StringComparison.Ordinal) ?? false);
		return !field.IsLiteral && !field.Name.StartsWith('<')
			&& (!field.IsInitOnly || concurrent || field.FieldType == typeof(StringBuilder) || field.FieldType == typeof(Random));
	}

	private static IEnumerable<string> MutableStaticFields(Type type)
		=> type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly)
			.Where(IsMutableState)
			.Select(field => (type.FullName ?? type.Name) + "." + field.Name + " (" + field.FieldType.Name + ")");

	/// <summary>
	/// The assembly references only assemblies of the base class library: no package and no other project, whatever the build adds to the
	/// compilation.
	/// </summary>
	[Fact]
	[Trait("Case", "TC-BASE-002")]
	public void Assembly_ReferencesOnlyTheBaseClassLibrary()
	{
		// Act
		AssemblyName[] references = _assembly.GetReferencedAssemblies();
		string[] outside = [.. references.Where(static name => !IsBaseClassLibrary(name)).Select(static name => name.FullName)];

		// Assert
		Assert.NotEmpty(references);
		Assert.True(outside.Length == 0, "The assembly references assemblies outside the base class library: " + string.Join("; ", outside));
	}

	/// <summary>
	/// The metadata names no member and no type from outside the base class library: a use of one (an extension method, a helper type)
	/// would make the library depend on a package or another project, which the core library must not.
	/// </summary>
	[Fact]
	[Trait("Case", "TC-BASE-002")]
	public void Assembly_UsesNothingOutsideTheBaseClassLibrary()
	{
		// Act
		string[] members = [.. NonBaseClassLibraryMembers()];
		string[] types = [.. TypeReferences().Where(static reference => reference.Scope.Length > 0 && !reference.Scope.StartsWith("System", StringComparison.Ordinal) && reference.Scope is not ("netstandard" or "mscorlib")).Select(static reference => reference.Namespace + "." + reference.Name)];

		// Assert
		Assert.True(members.Length == 0, "Members used from outside the base class library: " + string.Join(", ", members));
		Assert.True(types.Length == 0, "Types used from outside the base class library: " + string.Join(", ", types));
	}

	/// <summary>Each referenced assembly is one of the shared framework: it is found in the directory of the runtime, not next to the application.</summary>
	[Fact]
	[Trait("Case", "TC-BASE-002")]
	public void Assembly_ReferencedAssemblies_LiveInTheSharedFramework()
	{
		// Arrange
		string? framework = FrameworkDirectory;
		Assert.NotNull(framework);

		// Act
		string[] outside =
		[
			.. _assembly.GetReferencedAssemblies()
				.Where(name => !string.Equals(Path.GetDirectoryName(LocationOf(name)), framework, StringComparison.Ordinal))
				.Select(static name => name.FullName),
		];

		// Assert
		Assert.True(outside.Length == 0, "References outside the shared framework: " + string.Join("; ", outside));
	}

	/// <summary>The assembly refers to no other product of the repository.</summary>
	[Fact]
	[Trait("Case", "TC-BASE-002")]
	public void Assembly_ReferencesNoOtherProduct()
	{
		// Act
		string[] products = [.. _assembly.GetReferencedAssemblies().Select(static name => name.Name ?? string.Empty).Where(static name => name.StartsWith("GoldBull.", StringComparison.Ordinal))];

		// Assert
		Assert.True(products.Length == 0, "References to other projects: " + string.Join(", ", products));
	}

	/// <summary>The project file declares no package reference and no project reference (a foundation project without dependencies).</summary>
	[Fact]
	[Trait("Case", "TC-BASE-002")]
	public void Project_DeclaresNoPackageOrProjectReference()
	{
		// Arrange
		string? project = FindProjectFile();
		Assert.SkipUnless(project is not null, "The project file was not found above the test output folder.");

		// Act
		XDocument document = XDocument.Load(project);
		string[] references =
		[
			.. document.Descendants()
				.Where(static element => element.Name.LocalName is "PackageReference" or "ProjectReference" or "Reference" or "FrameworkReference")
				.Select(static element => element.Name.LocalName + " " + (element.Attribute("Include")?.Value ?? element.Attribute("Update")?.Value ?? string.Empty)),
		];

		// Assert
		Assert.True(references.Length == 0, "The project declares references: " + string.Join("; ", references));
	}

	/// <summary>
	/// The dependency manifest of the test host lists no dependency of the library.
	/// </summary>
	[Fact]
	[Trait("Case", "TC-BASE-002")]
	public void Assembly_DependencyManifest_ListsNoDependency()
	{
		// Arrange
		string path = Path.Combine(AppContext.BaseDirectory, typeof(AotGuardTests).Assembly.GetName().Name + ".deps.json");
		Assert.SkipUnless(File.Exists(path), "No dependency manifest was found next to the test assembly.");

		// Act
		using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
		List<string> dependencies = DeclaredDependencies(document.RootElement);

		// Assert
		Assert.True(dependencies.Count == 0, "The library declares dependencies: " + string.Join(", ", dependencies));
	}

	/// <summary>The assembly uses no reflection emission, expression trees, serializers or loaders: no type of those namespaces is referenced.</summary>
	[Fact]
	[Trait("Case", "TC-BASE-003")]
	public void Assembly_UsesNoForbiddenNamespaces()
	{
		// Act
		string[] used =
		[
			.. TypeReferences()
				.Where(static reference => _forbiddenNamespaces.Any(forbidden => reference.Namespace.StartsWith(forbidden, StringComparison.Ordinal)))
				.Select(static reference => reference.Namespace + "." + reference.Name),
		];

		// Assert
		Assert.True(used.Length == 0, "Forbidden types are used: " + string.Join(", ", used));
	}

	/// <summary>The assembly uses no type of <c>System.Reflection</c> but the attributes the compiler writes for the assembly itself.</summary>
	[Fact]
	[Trait("Case", "TC-BASE-003")]
	public void Assembly_UsesNoReflectionTypes()
	{
		// Act
		string[] used =
		[
			.. TypeReferences()
				.Where(static reference => string.Equals(reference.Namespace, "System.Reflection", StringComparison.Ordinal)
					&& !reference.Name.EndsWith("Attribute", StringComparison.Ordinal))
				.Select(static reference => reference.Namespace + "." + reference.Name),
		];

		// Assert
		Assert.True(used.Length == 0, "Reflection types are used: " + string.Join(", ", used));
	}

	/// <summary>The assembly does not create objects by name or type: no <c>Activator</c>, no <c>Type.GetType</c>, no <c>Assembly.Load</c>.</summary>
	[Fact]
	[Trait("Case", "TC-BASE-003")]
	public void Assembly_DoesNotActivateOrResolveTypesByName()
	{
		// Act
		string[] calls =
		[
			.. MemberReferences()
				.Where(static reference => reference.Parent is "System.Activator"
					|| (reference.Parent == "System.Type" && reference.Name is "GetType" or "GetMethod" or "GetProperty" or "GetField" or "InvokeMember")
					|| (reference.Parent == "System.Reflection.Assembly"))
				.Select(static reference => reference.Parent + "." + reference.Name),
		];

		// Assert
		Assert.True(calls.Length == 0, "Calls that need reflection: " + string.Join(", ", calls));
	}

	/// <summary>The assembly is marked trimmable and AOT-compatible.</summary>
	[Fact]
	[Trait("Case", "TC-BASE-003")]
	public void Assembly_IsMarkedTrimmableAndAotCompatible()
	{
		// Act
		Dictionary<string, string?> metadata = _assembly
			.GetCustomAttributes<AssemblyMetadataAttribute>()
			.ToDictionary(static attribute => attribute.Key, static attribute => attribute.Value, StringComparer.Ordinal);

		// Assert
		Assert.True(metadata.TryGetValue("IsTrimmable", out string? trimmable), "The assembly is not marked trimmable.");
		Assert.Equal("True", trimmable);
		Assert.True(metadata.TryGetValue("IsAotCompatible", out string? aot), "The assembly is not marked AOT-compatible.");
		Assert.Equal("True", aot);
	}

	/// <summary>No public member asks its callers for unreferenced code or dynamic code: the assembly is safe to trim and publish ahead of time.</summary>
	[Fact]
	[Trait("Case", "TC-BASE-003")]
	public void Assembly_PublicMembers_DemandNothingFromTheTrimmer()
	{
		// Act
		string[] demanding = [.. _assembly.GetTypes().SelectMany(DemandingMembers)];

		// Assert
		Assert.True(demanding.Length == 0, "Members that require unreferenced or dynamic code: " + string.Join(", ", demanding));
	}

	/// <summary>The assembly keeps no static mutable state: every static field is a constant or read-only, and none holds a cache or a random source.</summary>
	[Fact]
	[Trait("Case", "TC-BASE-004")]
	public void Assembly_HasNoStaticMutableState()
	{
		// Act
		string[] offenders = [.. _assembly.GetTypes().Where(IsLibraryType).SelectMany(MutableStaticFields)];

		// Assert
		Assert.True(offenders.Length == 0, "Static mutable state: " + string.Join(", ", offenders));
	}

	private static bool HasDemand(MemberInfo member)
		=> member.CustomAttributes.Any(static attribute =>
			attribute.AttributeType.FullName is "System.Diagnostics.CodeAnalysis.RequiresUnreferencedCodeAttribute"
				or "System.Diagnostics.CodeAnalysis.RequiresDynamicCodeAttribute"
				or "System.Diagnostics.CodeAnalysis.RequiresAssemblyFilesAttribute");
}
