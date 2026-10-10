// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

namespace GoldBull.ContainerLab.Testing;

/// <summary>
/// Keeps the <c>InternalsVisibleTo</c> list of the test library <c>ContainerLab.Testing</c> in step with the projects under
/// <c>test</c> that reference it.
/// </summary>
/// <remarks>
/// <para>
/// A project that references the library does so to use its internal types, so it needs an entry. An entry is justified by such a
/// reference, or by a reference to <c>NetTiller.TestKit</c>, which passes the library on.
/// </para>
/// <para>
/// A project that only receives the library through another project is not asked for an entry: most such projects use none of
/// the internal types, and one that does use them without an entry does not compile.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TestingConsumerListTests
{
	private const string LIBRARY = "ContainerLab.Testing";
	private const string KIT = "NetTiller.TestKit";
	private const string SOLUTION_FILE = "dotnet-projects.slnx";

	[Fact]
	public void EveryProjectThatReferencesTheLibrary_HasAnInternalsVisibleToEntry()
	{
		Dictionary<string, string[]> projects = ReadTestProjects();

		string[] consumers = [.. projects.Where(static project => project.Value.Contains(LIBRARY)).Select(static project => project.Key)];

		Assert.NotEmpty(consumers);
		Assert.Empty(consumers.Except(ReadEntries(), StringComparer.Ordinal).Order(StringComparer.Ordinal));
	}

	[Fact]
	public void EveryInternalsVisibleToEntry_NamesAProjectThatReferencesTheLibrary()
	{
		Dictionary<string, string[]> projects = ReadTestProjects();
		string[] entries = ReadEntries();

		string[] stale = [.. entries.Where(entry => !projects.TryGetValue(entry, out string[]? references) || !(references.Contains(LIBRARY) || references.Contains(KIT)))];

		Assert.NotEmpty(entries);
		Assert.Empty(stale);
	}

	// The assembly name of a test project is its file name between the shared prefix and suffix, which the entries spell as properties.
	private static string[] ReadEntries()
	{
		XDocument library = XDocument.Load(Path.Combine(FindRepositoryRoot(), "test", "foundation", "ContainerLab", "Testing", LIBRARY + ".csproj"));

		return
		[
			.. library.Descendants("InternalsVisibleTo").Select(static item => item.Attribute("Include")!.Value
				.Replace("$(AssemblyNamePrefix)", string.Empty, StringComparison.Ordinal)
				.Replace("$(AssemblyNameSuffix)", string.Empty, StringComparison.Ordinal)),
		];
	}

	// Every project under test, by name, with the names of the projects it references directly.
	private static Dictionary<string, string[]> ReadTestProjects()
	{
		string tests = Path.Combine(FindRepositoryRoot(), "test");

		return Directory.EnumerateFiles(tests, "*.csproj", SearchOption.AllDirectories)
			.Where(static path => !path.Split(Path.DirectorySeparatorChar).Any(static part => part is "bin" or "obj"))
			.ToDictionary(
				static path => Path.GetFileNameWithoutExtension(path),
				static path => XDocument.Load(path)
					.Descendants("ProjectReference")
					.Select(static reference => Path.GetFileNameWithoutExtension(reference.Attribute("Include")!.Value.Replace('\\', '/')))
					.ToArray(),
				StringComparer.Ordinal);
	}

	private static string FindRepositoryRoot()
	{
		for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, SOLUTION_FILE)))
			{
				return directory.FullName;
			}
		}

		throw new DirectoryNotFoundException($"No folder from '{AppContext.BaseDirectory}' upwards holds '{SOLUTION_FILE}'.");
	}
}
