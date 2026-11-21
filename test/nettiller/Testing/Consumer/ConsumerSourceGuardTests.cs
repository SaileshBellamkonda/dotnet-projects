// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace GoldBull.NetTiller.Testing.Consumer;

/// <summary>
/// Guards that the consumer samples are what they claim to be: written against the public surface of NetTiller.Core, NetTiller.Drivers and NetTiller.Testing only, as a project outside this repository would write them.
/// </summary>
/// <remarks>
/// <para>
/// This test project references the shared test library and its folder holds helpers of its own, and both come with global usings or sit in the namespace that encloses the samples, so a sample could call one of them without any <c>using</c> line that names it. The guard
/// therefore reads the code of every sample file (without its comments) and refuses: the names <c>TestKit</c> and <c>InternalsVisibleTo</c>; the name of every exported type of the shared test library and of every top-level type that this project declares in the enclosing
/// namespace (a generic type under its name without the arity); and the name of every static method of the exported static classes of the shared test library (which holds its extension methods and the members of its <c>extension</c> blocks) and of the static classes of the
/// enclosing namespace, internal ones included. A name that NetTiller.Core, NetTiller.Drivers or NetTiller.Testing exports as a member too is not refused as a method name, because by name alone the guard cannot tell the two apart; the compiler resolves it.
/// </para>
/// <para>
/// This file is not a sample: it names what a sample must not use and is the one file that the scan skips. The compiler guards the rest: no package that this project references grants it internals (a test below reads the grants), so a sample cannot name a type that is not
/// public.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConsumerSourceGuardTests
{
	private const string OWN_FILE = "ConsumerSourceGuardTests.cs";

	private const string ENCLOSING_NAMESPACE = "GoldBull.NetTiller.Testing";

	private static readonly string[] _sampleFiles =
	[
		"CommitConfirmedConsumerTests.cs",
		"DriverRegistryConsumerTests.cs",
		"LabDriver.cs",
		"LabHost.cs",
		"RecordingConsumerTests.cs",
		"RefusalConsumerTests.cs",
		"ReplayConsumerTests.cs",
	];

	private static readonly Lazy<Regex> _forbidden = new(static () => new Regex(
		@"\b(?:TestKit|InternalsVisibleTo|" + string.Join('|', ForbiddenTypeNames().Concat(ForbiddenMemberNames()).Select(Regex.Escape)) + @")\b",
		RegexOptions.CultureInvariant,
		TimeSpan.FromSeconds(10)));

	private static string SamplesDirectory()
	{
		for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, "dotnet-projects.slnx")))
			{
				return Path.Combine(directory.FullName, "test", "nettiller", "Testing", "Consumer");
			}
		}

		throw new InvalidOperationException("The repository root (dotnet-projects.slnx) was not found above the test binaries.");
	}

	/// <summary>Removes the arity from the name of a generic type.</summary>
	/// <param name="name">The name of the type, such as <c>Pair`2</c>.</param>
	/// <returns>The name that source code uses, such as <c>Pair</c>.</returns>
	internal static string StripArity(string name)
	{
		int tick = name.IndexOf('`', StringComparison.Ordinal);
		return tick < 0 ? name : name[..tick];
	}

	private static bool IsIdentifier(string name) =>
		name.Length > 0 && !char.IsDigit(name[0]) && name.All(static character => char.IsLetterOrDigit(character) || character == '_');

	// The top-level types that this project declares in the namespace that encloses the samples.
	private static IEnumerable<Type> EnclosingTypes() =>
		typeof(ConsumerSourceGuardTests).Assembly.GetTypes().Where(static type => type.Namespace == ENCLOSING_NAMESPACE && !type.IsNested);

	private static bool IsStatic(Type type) => type.IsAbstract && type.IsSealed;

	// The names of the types that a sample must not use: the exported types of the shared test library and the top-level types of the enclosing namespace, without the arity.
	private static HashSet<string> ForbiddenTypeNames() =>
		[.. typeof(TestRegistries).Assembly.GetExportedTypes().Concat(EnclosingTypes()).Select(static type => StripArity(type.Name)).Where(IsIdentifier)];

	// The names of the static methods that a sample must not call without naming the class: those of the exported static classes of the shared test library and of the static classes of the enclosing namespace, whatever their accessibility. The members of a C# 14
	// extension block are static methods of the class that holds the block, so they are among them. A name that a package of the consumer exports as a member too is left out.
	private static HashSet<string> ForbiddenMemberNames()
	{
		HashSet<string> names = [];
		foreach (Type type in typeof(TestRegistries).Assembly.GetExportedTypes().Concat(EnclosingTypes()).Where(IsStatic))
		{
			foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
			{
				_ = names.Add(method.Name);
			}
		}

		foreach (Assembly package in (Assembly[])[typeof(INetTillerClient).Assembly, typeof(UmbrellaDriverExtensions).Assembly, typeof(ManualTimeProvider).Assembly])
		{
			foreach (Type type in package.GetExportedTypes())
			{
				foreach (MemberInfo member in type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
				{
					_ = names.Remove(member.Name);
				}
			}
		}

		_ = names.RemoveWhere(static name => !IsIdentifier(name));
		return names;
	}

	/// <summary>Removes the comments from C# source and leaves everything else, strings and characters included, as it is.</summary>
	/// <param name="source">The source text.</param>
	/// <returns>The source without its line comments and block comments; a <c>//</c> inside a string, a verbatim string, a raw string or a character literal is not a comment.</returns>
	internal static string StripComments(string source)
	{
		StringBuilder code = new(source.Length);
		int index = 0;
		while (index < source.Length)
		{
			char current = source[index];
			char next = index + 1 < source.Length ? source[index + 1] : '\0';
			if (current == '/' && next == '/')
			{
				while (index < source.Length && source[index] != '\n')
				{
					index++;
				}
			}
			else if (current == '/' && next == '*')
			{
				int end = source.IndexOf("*/", index + 2, StringComparison.Ordinal);
				index = end < 0 ? source.Length : end + 2;
				_ = code.Append(' ');
			}
			else if (current == '"')
			{
				index = CopyString(source, index, code);
			}
			else if (current == '\'')
			{
				index = CopyCharacter(source, index, code);
			}
			else
			{
				_ = code.Append(current);
				index++;
			}
		}

		return code.ToString();
	}

	// Copies a string literal that starts at the quote at the index and returns the index after it: a raw string ends at a run of as many quotes as it started with, a verbatim string at a quote that is not doubled, any other string at a quote that is not escaped.
	private static int CopyString(string source, int start, StringBuilder code)
	{
		int quotes = 0;
		while (start + quotes < source.Length && source[start + quotes] == '"')
		{
			quotes++;
		}

		bool verbatim = start > 0 && (source[start - 1] == '@' || (source[start - 1] == '$' && start > 1 && source[start - 2] == '@'));
		int index = start + (quotes >= 3 ? quotes : 1);
		_ = code.Append(source, start, index - start);
		while (index < source.Length)
		{
			char current = source[index];
			if (quotes >= 3)
			{
				int run = 0;
				while (index + run < source.Length && source[index + run] == '"')
				{
					run++;
				}

				if (run >= quotes)
				{
					_ = code.Append(source, index, run);
					return index + run;
				}

				_ = code.Append(source, index, Math.Max(run, 1));
				index += Math.Max(run, 1);
			}
			else if (current == '\\' && !verbatim && index + 1 < source.Length)
			{
				_ = code.Append(source, index, 2);
				index += 2;
			}
			else if (current == '"' && verbatim && index + 1 < source.Length && source[index + 1] == '"')
			{
				_ = code.Append("\"\"");
				index += 2;
			}
			else
			{
				_ = code.Append(current);
				index++;
				if (current == '"')
				{
					return index;
				}
			}
		}

		return index;
	}

	// Copies a character literal that starts at the quote at the index and returns the index after it.
	private static int CopyCharacter(string source, int start, StringBuilder code)
	{
		int index = start + 1;
		_ = code.Append('\'');
		while (index < source.Length)
		{
			char current = source[index];
			if (current == '\\' && index + 1 < source.Length)
			{
				_ = code.Append(source, index, 2);
				index += 2;
				continue;
			}

			_ = code.Append(current);
			index++;
			if (current == '\'')
			{
				break;
			}
		}

		return index;
	}

	/// <summary>Finds what a sample must not use in the source of one file.</summary>
	/// <param name="source">The source text.</param>
	/// <returns>The distinct forbidden names that the code holds (its comments left out), in ordinal order.</returns>
	internal static string[] Offences(string source) =>
		[.. _forbidden.Value.Matches(StripComments(source)).Select(static match => match.Value).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

	/// <summary>Scans a folder of samples, the folders below it included.</summary>
	/// <param name="directory">The folder.</param>
	/// <returns>The relative paths of the files that were scanned, with a slash as the separator and without this file, and one text such as <c>Sub/B.cs: TestKit</c> for each forbidden name that a file holds.</returns>
	internal static (string[] Files, string[] Offences) Scan(string directory)
	{
		string[] files = [.. Directory.GetFiles(directory, "*.cs", SearchOption.AllDirectories)
			.Select(path => Path.GetRelativePath(directory, path).Replace('\\', '/'))
			.Where(static path => path != OWN_FILE)
			.Order(StringComparer.Ordinal)];
		string[] offences = [.. files.SelectMany(file => Offences(File.ReadAllText(Path.Combine(directory, file))).Select(name => file + ": " + name))];
		return (files, offences);
	}

	/// <summary>
	/// Verifies that the sample files of the folder, the folders below it included, are exactly the ones this guard knows, and that none of them holds a forbidden name.
	/// </summary>
	[Fact]
	public void Samples_OfTheConsumerFolder_UseNothingThatAConsumerOfThePackagesLacks()
	{
		// Act
		(string[] files, string[] offences) = Scan(SamplesDirectory());

		// Assert
		Assert.Equal(_sampleFiles, files);
		Assert.Empty(offences);
	}

	/// <summary>
	/// Verifies that the guard refuses what it says it refuses, row by row: an internal extension method of this project, a static method that is a member of a C# 14 extension block of the shared test library, an extension method of the shared test library, a type of this
	/// project, and the names that must not occur in code, also after a <c>//</c> inside a string, a verbatim string, a raw string or beside a character literal.
	/// </summary>
	/// <param name="code">The code of a sample.</param>
	/// <param name="expected">The one forbidden name that the code holds.</param>
	[Theory]
	[InlineData("services.AddHost();", "AddHost")]
	[InlineData("TransportDescriptor descriptor = TransportDescriptor.ForSshLike();", "ForSshLike")]
	[InlineData("services.AddNetTillerWithDefaultDrivers();", "AddNetTillerWithDefaultDrivers")]
	[InlineData("_ = typeof(TestRegistries);", "TestRegistries")]
	[InlineData("string name = Hosts.DEVICE_HOST;", "Hosts")]
	[InlineData("global::GoldBull.NetTiller.TestKit.Foo();", "TestKit")]
	[InlineData("[assembly: InternalsVisibleTo(\"x\")]", "InternalsVisibleTo")]
	[InlineData("Console.WriteLine(\"http://example.test\"); TestKit.Zzz();", "TestKit")]
	[InlineData("string path = @\"C:\\a//b\"; TestKit.Zzz();", "TestKit")]
	[InlineData("string raw = \"\"\"a//b\"\"\"; TestKit.Zzz();", "TestKit")]
	[InlineData("char quote = '\"'; TestKit.Zzz();", "TestKit")]
	[InlineData("string text = \"a \\\" // b\"; TestKit.Zzz();", "TestKit")]
	[InlineData("/* a // b */ TestKit.Zzz();", "TestKit")]
	public void Offences_OfCodeThatUsesWhatAConsumerLacks_NameIt(string code, string expected)
	{
		// Act
		string[] offences = Offences(code);

		// Assert
		Assert.Equal([expected], offences);
	}

	/// <summary>
	/// Verifies that the guard does not refuse what a consumer may write: a forbidden name that only a comment holds (also one after a string or after a character literal that holds a quote), a name that NetTiller.Testing itself exports as a member (<c>For</c> of the device directory), and code that holds no forbidden name.
	/// </summary>
	/// <param name="code">The code of a sample.</param>
	[Theory]
	[InlineData("// TestKit Hosts AddHost\nint a = 1;")]
	[InlineData("/// <summary>TestKit</summary>\nint a = 1;")]
	[InlineData("/* TestKit */ int a = 1;")]
	[InlineData("string text = \"x\"; // TestKit")]
	[InlineData("char quote = '\"'; // TestKit")]
	[InlineData("InMemoryDevice device = devices.For(\"lab1\");")]
	[InlineData("INetTillerBuilder builder = services.AddNetTiller().UseFakeDeviceProtocol();")]
	public void Offences_OfCodeThatAConsumerMayWrite_AreNone(string code)
	{
		// Act
		string[] offences = Offences(code);

		// Assert
		Assert.Empty(offences);
	}

	/// <summary>
	/// Verifies that a generic type of the shared test library is refused under its name in source code, which has no arity: the name of every generic exported type, without its arity, is a forbidden type name, and the arity is cut at the first backtick.
	/// </summary>
	[Fact]
	public void ForbiddenTypeNames_OfTheSharedTestLibrary_HoldGenericTypesWithoutTheirArity()
	{
		// Arrange
		Type[] generics = [.. typeof(TestRegistries).Assembly.GetExportedTypes().Where(static type => type.IsGenericTypeDefinition)];

		// Act
		HashSet<string> names = ForbiddenTypeNames();

		// Assert
		Assert.NotEmpty(generics);
		Assert.All(generics, type => Assert.Contains(StripArity(type.Name), names));
		Assert.DoesNotContain(names, static name => name.Contains('`', StringComparison.Ordinal));
		Assert.Equal("Pair", StripArity("Pair`2"));
		Assert.Equal("Plain", StripArity("Plain"));
	}

	/// <summary>
	/// Verifies that a scan covers the folders below the folder of the samples and names a file by its relative path: a file in a subfolder is found and judged, and this guard file is skipped only at the top of the folder.
	/// </summary>
	[Fact]
	public void Scan_OfAFolderWithASubfolder_JudgesTheNestedFileByItsRelativePath()
	{
		// Arrange
		string directory = Path.Combine(Path.GetTempPath(), "nettiller-consumer-guard-" + Guid.NewGuid().ToString("N"));
		_ = Directory.CreateDirectory(Path.Combine(directory, "Sub"));
		File.WriteAllText(Path.Combine(directory, "A.cs"), "int a = 1;");
		File.WriteAllText(Path.Combine(directory, OWN_FILE), "TestKit.Zzz();");
		File.WriteAllText(Path.Combine(directory, "Sub", "B.cs"), "TestKit.Zzz();");
		File.WriteAllText(Path.Combine(directory, "Sub", OWN_FILE), "InternalsVisibleTo");

		try
		{
			// Act
			(string[] files, string[] offences) = Scan(directory);

			// Assert
			Assert.Equal(["A.cs", "Sub/B.cs", "Sub/" + OWN_FILE], files);
			Assert.Equal(["Sub/B.cs: TestKit", "Sub/" + OWN_FILE + ": InternalsVisibleTo"], offences);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	/// <summary>
	/// Verifies that no package that this test project references, directly or through another, grants internals to this project: a sample that is compiled in this project reaches the public surface of the packages and nothing else. The packages that the check must have seen
	/// are named, so that a walk that finds nothing fails.
	/// </summary>
	[Fact]
	public void Packages_ReferencedByTheTestProject_GrantNoInternalsToIt()
	{
		// Arrange
		Assembly own = typeof(ConsumerSourceGuardTests).Assembly;
		string ownName = own.GetName().Name!;
		HashSet<string> inspected = [];
		Queue<Assembly> queue = new([own]);
		List<string> grants = [];

		// Act
		while (queue.TryDequeue(out Assembly? assembly))
		{
			foreach (AssemblyName reference in assembly.GetReferencedAssemblies())
			{
				if (reference.Name is not { } name || !name.StartsWith("GoldBull.", StringComparison.Ordinal) || !inspected.Add(name))
				{
					continue;
				}

				Assembly loaded = Assembly.Load(reference);
				queue.Enqueue(loaded);
				grants.AddRange(loaded.GetCustomAttributes<InternalsVisibleToAttribute>()
					.Where(grant => new AssemblyName(grant.AssemblyName).Name == ownName)
					.Select(_ => name));
			}
		}

		// Assert
		Assert.Empty(grants);
		Assert.Contains("GoldBull.NetTiller.Core", inspected);
		Assert.Contains("GoldBull.NetTiller.Drivers", inspected);
		Assert.Contains("GoldBull.NetTiller.Testing", inspected);
	}

	/// <summary>
	/// Verifies that the package under test grants no internals to any assembly, so a sample that is compiled in another assembly reaches the public surface of the package and nothing else.
	/// </summary>
	[Fact]
	public void Package_OfTheTestSupport_GrantsNoInternalsToAnyAssembly()
	{
		// Act
		IEnumerable<InternalsVisibleToAttribute> grants = typeof(ManualTimeProvider).Assembly.GetCustomAttributes<InternalsVisibleToAttribute>();

		// Assert
		Assert.Empty(grants);
	}
}
