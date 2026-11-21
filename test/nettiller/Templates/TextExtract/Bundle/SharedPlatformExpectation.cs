// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Bundle;

/// <summary>
/// The platforms that the platform file of the shared bundle must list: the template platforms of the drivers of the default registry whose defining assembly has no folder of vendor templates.
/// </summary>
/// <remarks>
/// <para>
/// The rule holds at every state of the move of a vendor out of the shared bundle. While the vendor driver is in the built-in registry, or has moved but its templates are still in the shared bundle (its assembly has no
/// <c>templates</c> folder yet), the shared file lists the platforms of the vendor. Once the templates have moved (the assembly has a <c>templates</c> folder and a platform file of its own), the shared file no longer lists them.
/// A vendor that never gets a <c>templates</c> folder keeps its platforms in the shared file.
/// </para>
/// <para>
/// The aggregate tests of the umbrella package apply the same rule to all folders, from the project closure of their own project; a test project does not link the sources of another one, so this project holds a copy of the rule and
/// pins it with the same cases (<see cref="SharedPlatformRuleTests"/>).
/// </para>
/// <para>
/// The rule assumes that the move of a vendor removes the row of its driver from the built-in drivers and that the driver type is defined in the assembly of the vendor project; the first vendor project confirms or corrects it.
/// </para>
/// </remarks>
internal static class SharedPlatformExpectation
{
	private const string SOLUTION_FILE = "dotnet-projects.slnx";
	private const string VENDOR_ROOT = "src/nettiller/Drivers";
	private const string PROJECT_PREFIX = "NetTiller.Drivers.";
	private const string PROJECT_EXTENSION = ".csproj";
	private const string TEMPLATES_FOLDER = "templates";
	private const string ASSEMBLY_PREFIX = "GoldBull.";

	/// <summary>Finds the root of the repository above the test binaries.</summary>
	/// <returns>The directory that holds the solution file.</returns>
	/// <exception cref="InvalidOperationException">No solution file is found above the binaries.</exception>
	internal static string FindRepositoryRoot()
	{
		for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, SOLUTION_FILE)))
			{
				return directory.FullName;
			}
		}

		throw new InvalidOperationException("The repository root (" + SOLUTION_FILE + ") was not found above the test binaries.");
	}

	/// <summary>Finds the assemblies of the vendor projects that have a folder of templates.</summary>
	/// <param name="repositoryRoot">The root of the repository.</param>
	/// <returns>The simple assembly names of the vendor projects below the vendor root that have a <c>templates</c> folder next to the project file; a vendor project is a file named <c>NetTiller.Drivers.&lt;Vendor&gt;.csproj</c> with one segment for the vendor.</returns>
	internal static IReadOnlySet<string> VendorAssembliesWithTemplates(string repositoryRoot)
	{
		ArgumentNullException.ThrowIfNull(repositoryRoot);

		HashSet<string> assemblies = new(StringComparer.Ordinal);
		string root = Path.Combine(repositoryRoot, VENDOR_ROOT.Replace('/', Path.DirectorySeparatorChar));
		if (!Directory.Exists(root))
		{
			return assemblies;
		}

		foreach (string project in Directory.EnumerateFiles(root, "*" + PROJECT_EXTENSION, SearchOption.AllDirectories))
		{
			string fileName = Path.GetFileName(project);
			if (!fileName.StartsWith(PROJECT_PREFIX, StringComparison.Ordinal) || fileName.Length <= PROJECT_PREFIX.Length + PROJECT_EXTENSION.Length)
			{
				continue;
			}

			string vendor = fileName[PROJECT_PREFIX.Length..^PROJECT_EXTENSION.Length];
			if (!vendor.Contains('.', StringComparison.Ordinal) && Directory.Exists(Path.Combine(Path.GetDirectoryName(project)!, TEMPLATES_FOLDER)))
			{
				_ = assemblies.Add(ASSEMBLY_PREFIX + Path.GetFileNameWithoutExtension(project));
			}
		}

		return assemblies;
	}

	/// <summary>Applies the rule to the platforms of the drivers of a registry, by the assembly that defines each driver.</summary>
	/// <param name="platformsByAssembly">The template platforms of the drivers of the default registry, by the simple name of the assembly that defines the driver.</param>
	/// <param name="vendorAssemblies">The assemblies that have a folder of vendor templates.</param>
	/// <returns>The platforms of the drivers whose assembly is not in <paramref name="vendorAssemblies"/>, each once, in the ordinal order.</returns>
	internal static string[] Expected(IReadOnlyDictionary<string, string[]> platformsByAssembly, IReadOnlySet<string> vendorAssemblies)
	{
		ArgumentNullException.ThrowIfNull(platformsByAssembly);
		ArgumentNullException.ThrowIfNull(vendorAssemblies);

		return
		[
			.. platformsByAssembly
				.Where(pair => !vendorAssemblies.Contains(pair.Key))
				.SelectMany(static pair => pair.Value)
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal),
		];
	}

	/// <summary>Applies the rule to a registry.</summary>
	/// <param name="registry">The default registry.</param>
	/// <param name="vendorAssemblies">The assemblies that have a folder of vendor templates.</param>
	/// <returns>The platforms that the shared file must list, in the ordinal order.</returns>
	internal static string[] OfRegistry(DeviceDriverRegistry registry, IReadOnlySet<string> vendorAssemblies)
	{
		ArgumentNullException.ThrowIfNull(registry);

		Dictionary<string, string[]> byAssembly = registry.DeviceTypes
			.GroupBy(deviceType => registry.Resolve(deviceType).GetType().Assembly.GetName().Name!, StringComparer.Ordinal)
			.ToDictionary(static group => group.Key, group => group.SelectMany(deviceType => registry.Resolve(deviceType).GetTemplatePlatforms(deviceType)).ToArray(), StringComparer.Ordinal);
		return Expected(byAssembly, vendorAssemblies);
	}
}
