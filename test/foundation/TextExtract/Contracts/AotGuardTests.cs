// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Xml.Linq;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Contracts;

/// <summary>
/// Guards for the packaging and trimming promises of section 8.1 of the TextExtract specification: the assembly references nothing outside the base class library
/// (no package, no other product), uses no reflection, expression trees or serializers, is marked trimmable and AOT-compatible,
/// demands nothing unreferenced of its callers, and keeps no static mutable state. A publish with ahead-of-time compilation is
/// the real check; these tests catch the regressions that would break it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AotGuardTests
{
	private static readonly Assembly ASSEMBLY = typeof(TextExtractTemplate).Assembly;

	private static readonly string[] FORBIDDEN_NAMESPACES =
	[
		"System.Reflection.Emit",
		"System.Linq.Expressions",
		"System.Text.Json",
		"System.Xml",
		"System.Runtime.Serialization",
		"System.Runtime.Loader",
		"System.CodeDom",
	];

	private static string FrameworkDirectory => Path.GetDirectoryName(typeof(object).Assembly.Location)!;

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

	private static List<(string Namespace, string Name, string Scope)> TypeReferences()
	{
		List<(string, string, string)> references = [];
		using FileStream stream = File.OpenRead(ASSEMBLY.Location);
		using PEReader peReader = new(stream);
		MetadataReader metadata = peReader.GetMetadataReader();
		foreach (TypeReferenceHandle handle in metadata.TypeReferences)
		{
			TypeReference reference = metadata.GetTypeReference(handle);
			string assemblyName = string.Empty;
			if (reference.ResolutionScope.Kind == HandleKind.AssemblyReference)
			{
				assemblyName = metadata.GetString(metadata.GetAssemblyReference((AssemblyReferenceHandle)reference.ResolutionScope).Name);
			}

			references.Add((metadata.GetString(reference.Namespace), metadata.GetString(reference.Name), assemblyName));
		}

		return references;
	}

	private static List<(string Parent, string Name)> MemberReferences()
	{
		List<(string, string)> references = [];
		using FileStream stream = File.OpenRead(ASSEMBLY.Location);
		using PEReader peReader = new(stream);
		MetadataReader metadata = peReader.GetMetadataReader();
		foreach (MemberReferenceHandle handle in metadata.MemberReferences)
		{
			MemberReference reference = metadata.GetMemberReference(handle);
			if (reference.Parent.Kind == HandleKind.TypeReference)
			{
				TypeReference parent = metadata.GetTypeReference((TypeReferenceHandle)reference.Parent);
				string parentName = metadata.GetString(parent.Namespace) + "." + metadata.GetString(parent.Name);
				references.Add((parentName, metadata.GetString(reference.Name)));
			}
		}

		return references;
	}

	private static List<string> NonBaseClassLibraryMembers()
	{
		List<string> members = [];
		using FileStream stream = File.OpenRead(ASSEMBLY.Location);
		using PEReader peReader = new(stream);
		MetadataReader metadata = peReader.GetMetadataReader();
		foreach (MemberReferenceHandle handle in metadata.MemberReferences)
		{
			MemberReference reference = metadata.GetMemberReference(handle);
			if (reference.Parent.Kind != HandleKind.TypeReference)
			{
				continue;
			}

			TypeReference parent = metadata.GetTypeReference((TypeReferenceHandle)reference.Parent);
			if (parent.ResolutionScope.Kind != HandleKind.AssemblyReference)
			{
				continue;
			}

			string scope = metadata.GetString(metadata.GetAssemblyReference((AssemblyReferenceHandle)parent.ResolutionScope).Name);
			if (!scope.StartsWith("System", StringComparison.Ordinal) && scope is not ("netstandard" or "mscorlib"))
			{
				members.Add(scope + ": " + metadata.GetString(parent.Namespace) + "." + metadata.GetString(parent.Name) + "." + metadata.GetString(reference.Name));
			}
		}

		return members;
	}

	/// <summary>
	/// The assembly references only assemblies of the base class library: no package and no other project, whatever the build adds to the
	/// compilation.
	/// </summary>
	[Fact]
	public void Assembly_ReferencesOnlyTheBaseClassLibrary()
	{
		// Act
		AssemblyName[] references = ASSEMBLY.GetReferencedAssemblies();
		string[] outside = [.. references.Where(static name => !IsBaseClassLibrary(name)).Select(static name => name.FullName)];

		// Assert
		Assert.NotEmpty(references);
		Assert.True(outside.Length == 0, "The assembly references assemblies outside the base class library: " + string.Join("; ", outside));
	}

	/// <summary>
	/// The metadata names no member and no type from outside the base class library: a use of one (an extension method, a helper type)
	/// would make the library depend on a package or another project, which section 8.1 forbids.
	/// </summary>
	[Fact]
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
	public void Assembly_ReferencedAssemblies_LiveInTheSharedFramework()
	{
		// Arrange
		string framework = FrameworkDirectory;

		// Act
		string[] outside =
		[
			.. ASSEMBLY.GetReferencedAssemblies()
				.Where(name => !string.Equals(Path.GetDirectoryName(LocationOf(name)), framework, StringComparison.Ordinal))
				.Select(static name => name.FullName),
		];

		// Assert
		Assert.True(outside.Length == 0, "References outside the shared framework: " + string.Join("; ", outside));
	}

	/// <summary>The assembly refers to no other product of the repository.</summary>
	[Fact]
	public void Assembly_ReferencesNoOtherProduct()
	{
		// Act
		string[] products = [.. ASSEMBLY.GetReferencedAssemblies().Select(static name => name.Name ?? string.Empty).Where(static name => name.StartsWith("GoldBull.", StringComparison.Ordinal))];

		// Assert
		Assert.True(products.Length == 0, "References to other projects: " + string.Join(", ", products));
	}

	/// <summary>The project file declares no package reference and no project reference (section 8.1: a foundation project without dependencies).</summary>
	[Fact]
	public void Project_DeclaresNoPackageOrProjectReference()
	{
		// Arrange
		string? directory = AppContext.BaseDirectory;
		string? project = null;
		while (directory is not null && project is null)
		{
			string candidate = Path.Combine(directory, "src", "foundation", "TextExtract", "TextExtract.csproj");
			project = File.Exists(candidate) ? candidate : null;
			directory = Path.GetDirectoryName(directory);
		}

		Assert.SkipUnless(project is not null, "The project file was not found above the test output folder.");

		// Act
		XDocument document = XDocument.Load(project!);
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
	public void Assembly_DependencyManifest_ListsNoDependency()
	{
		// Arrange
		string path = Path.Combine(AppContext.BaseDirectory, typeof(AotGuardTests).Assembly.GetName().Name + ".deps.json");
		Assert.SkipUnless(File.Exists(path), "No dependency manifest was found next to the test assembly.");

		// Act
		using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
		List<string> dependencies = [];
		foreach (JsonProperty target in document.RootElement.GetProperty("targets").EnumerateObject())
		{
			foreach (JsonProperty library in target.Value.EnumerateObject())
			{
				if (library.Name.StartsWith(ASSEMBLY.GetName().Name + "/", StringComparison.Ordinal)
					&& library.Value.TryGetProperty("dependencies", out JsonElement declared))
				{
					dependencies.AddRange(declared.EnumerateObject().Select(static property => property.Name));
				}
			}
		}

		// Assert
		Assert.True(dependencies.Count == 0, "The library declares dependencies: " + string.Join(", ", dependencies));
	}

	/// <summary>The assembly uses no reflection emission, expression trees, serializers or loaders: no type of those namespaces is referenced.</summary>
	[Fact]
	public void Assembly_UsesNoForbiddenNamespaces()
	{
		// Act
		string[] used =
		[
			.. TypeReferences()
				.Where(static reference => FORBIDDEN_NAMESPACES.Any(forbidden => reference.Namespace.StartsWith(forbidden, StringComparison.Ordinal)))
				.Select(static reference => reference.Namespace + "." + reference.Name),
		];

		// Assert
		Assert.True(used.Length == 0, "Forbidden types are used: " + string.Join(", ", used));
	}

	/// <summary>The assembly uses no type of <c>System.Reflection</c> but the attributes the compiler writes for the assembly itself.</summary>
	[Fact]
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
	public void Assembly_IsMarkedTrimmableAndAotCompatible()
	{
		// Act
		Dictionary<string, string?> metadata = ASSEMBLY
			.GetCustomAttributes<AssemblyMetadataAttribute>()
			.ToDictionary(static attribute => attribute.Key, static attribute => attribute.Value, StringComparer.Ordinal);

		// Assert
		Assert.True(metadata.TryGetValue("IsTrimmable", out string? trimmable), "The assembly is not marked trimmable.");
		Assert.Equal("True", trimmable);
		if (metadata.TryGetValue("IsAotCompatible", out string? aot))
		{
			Assert.Equal("True", aot);
		}
	}

	/// <summary>No public member asks its callers for unreferenced code or dynamic code: the assembly is safe to trim and publish ahead of time.</summary>
	[Fact]
	public void Assembly_PublicMembers_DemandNothingFromTheTrimmer()
	{
		// Act
		List<string> demanding = [];
		foreach (Type type in ASSEMBLY.GetTypes())
		{
			const BindingFlags ALL = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
			if (HasDemand(type))
			{
				demanding.Add(type.FullName ?? type.Name);
			}

			foreach (MemberInfo member in type.GetMembers(ALL))
			{
				if (HasDemand(member))
				{
					demanding.Add((type.FullName ?? type.Name) + "." + member.Name);
				}
			}
		}

		// Assert
		Assert.True(demanding.Count == 0, "Members that require unreferenced or dynamic code: " + string.Join(", ", demanding));
	}

	/// <summary>The assembly keeps no static mutable state: every static field is a constant or read-only, and none holds a cache or a random source.</summary>
	[Fact]
	public void Assembly_HasNoStaticMutableState()
	{
		// Act
		List<string> offenders = [];
		foreach (Type type in ASSEMBLY.GetTypes())
		{
			// The code coverage tool adds tracker types with mutable static fields to an instrumented assembly; they are not part of the engine.
			if (type.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false)
				|| (type.FullName?.StartsWith("Microsoft.CodeCoverage.", StringComparison.Ordinal) ?? false))
			{
				continue;
			}

			foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
			{
				if (field.IsLiteral || field.Name.StartsWith('<'))
				{
					continue;
				}

				bool mutableType = field.FieldType.IsGenericType
					&& (field.FieldType.GetGenericTypeDefinition().FullName?.StartsWith("System.Collections.Concurrent.", StringComparison.Ordinal) ?? false);
				mutableType |= field.FieldType == typeof(StringBuilder) || field.FieldType == typeof(Random);
				if (!field.IsInitOnly || mutableType)
				{
					offenders.Add((type.FullName ?? type.Name) + "." + field.Name + " (" + field.FieldType.Name + ")");
				}
			}
		}

		// Assert
		Assert.True(offenders.Count == 0, "Static mutable state: " + string.Join(", ", offenders));
	}

	/// <summary>No static state is observable: two libraries over the same catalog have separate caches (section 8.1, section 8.7).</summary>
	[Fact]
	public void Library_Caches_AreNotShared()
	{
		// Arrange
		int firstCalls = 0;
		int secondCalls = 0;
		TemplateCatalog catalog = TemplateCatalog.Parse("catalog 1\n").Catalog!;
		const string TEMPLATE = "textextract 1\nfield A `x`\nstate S\n  match `{{A}}`\n";
		TemplateLibrary first = new(catalog, _ => { firstCalls++; return TEMPLATE; });
		TemplateLibrary second = new(catalog, _ => { secondCalls++; return TEMPLATE; });

		// Act
		_ = first.GetTemplate("t");
		_ = first.GetTemplate("t");
		_ = second.GetTemplate("t");
		_ = second.GetTemplate("t");

		// Assert
		Assert.Equal(1, firstCalls);
		Assert.Equal(1, secondCalls);
	}

	/// <summary>Templates read from the same text are separate objects: nothing is interned between them.</summary>
	[Fact]
	public void Parse_SameTextTwice_GivesSeparateTemplates()
	{
		// Arrange
		const string TEMPLATE = "textextract 1\nfield A `x`\nstate S\n  match `{{A}}`\n";

		// Act
		TextExtractTemplate first = Compile(TEMPLATE);
		TextExtractTemplate second = Compile(TEMPLATE);

		// Assert
		Assert.NotSame(first, second);
		Assert.NotSame(first.Fields, second.Fields);
	}

	private static bool HasDemand(MemberInfo member)
	{
		return member.CustomAttributes.Any(static attribute =>
			attribute.AttributeType.FullName is "System.Diagnostics.CodeAnalysis.RequiresUnreferencedCodeAttribute"
				or "System.Diagnostics.CodeAnalysis.RequiresDynamicCodeAttribute"
				or "System.Diagnostics.CodeAnalysis.RequiresAssemblyFilesAttribute");
	}
}
