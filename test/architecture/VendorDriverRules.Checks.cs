// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

internal static partial class VendorDriverRules
{
	private static IEnumerable<string> CheckVendorReferences(ProjectNode vendor)
	{
		foreach (ProjectEdge edge in vendor.References.OrderBy(static edge => edge.Name, StringComparer.Ordinal))
		{
			if (edge.Name is CORE_NAME or PROFILES_NAME)
			{
				continue;
			}

			yield return $"{vendor.Name} references {edge.Name}{DescribeForVendor(edge.Name)}";
		}

		if (!ReferencesCore(vendor))
		{
			yield return $"{vendor.Name} does not reference {CORE_NAME}";
		}
	}

	private static IEnumerable<string> CheckVendorManifest(string name, ProjectManifest manifest)
	{
		foreach (string id in manifest.PackageReferences)
		{
			yield return $"{name} declares package {id}";
		}

		foreach (string id in manifest.FrameworkReferences.Where(static id => NetTillerStandaloneRules.IsWebHostPackage(id)))
		{
			yield return $"{name} declares FrameworkReference {id}";
		}

		if (NetTillerStandaloneRules.IsWebHostSdk(manifest.Sdk))
		{
			yield return $"{name} uses SDK {manifest.Sdk}";
		}
	}

	private static IEnumerable<string> CheckVendorGrants(string name, IReadOnlyList<string> grants)
	{
		string ownTests = name + TEST_PROJECT_SUFFIX;

		if (grants.Count == 0)
		{
			yield return $"{name} grants no InternalsVisibleTo, but its test project {ownTests} needs one";
		}

		foreach (string grant in grants.Where(grant => !string.Equals(grant, ownTests, StringComparison.Ordinal)))
		{
			yield return $"{name} grants InternalsVisibleTo to {grant}, which is not its own test project {ownTests}";
		}

		if (grants.Count > 1)
		{
			yield return $"{name} grants {grants.Count} InternalsVisibleTo items, but exactly one is allowed";
		}
	}

	// The two shapes that a project file below the drivers folder may have: the umbrella in the folder itself, and a vendor in a folder named like its vendor segment.
	private static bool IsConformingLocation(string path)
	{
		string withoutExtension = path[..^PROJECT_EXTENSION.Length];
		string name = withoutExtension[(withoutExtension.LastIndexOf('/') + 1)..];

		return string.Equals(withoutExtension, $"{DRIVERS_FOLDER}/{UMBRELLA_NAME}", StringComparison.Ordinal)
			|| (!string.IsNullOrWhiteSpace(name) && IsVendorProject(name) && string.Equals(withoutExtension, $"{DRIVERS_FOLDER}/{name[VENDOR_PREFIX.Length..]}/{name}", StringComparison.Ordinal));
	}

	private static bool ReferencesCore(ProjectNode project) =>
		project.References.Any(static edge => string.Equals(edge.Name, CORE_NAME, StringComparison.Ordinal));

	// What a referenced project is, for the line that names it; empty for a project that falls under none of the forbidden things, which is then forbidden only for not being allowed.
	private static string DescribeForVendor(string referenced) => referenced switch
	{
		_ when IsTextExtractProject(referenced) => ", a TextExtract project",
		_ when IsVendorProject(referenced) => ", another vendor project",
		_ when NetTillerStandaloneRules.IsProtocolProject(referenced) => ", a protocol package",
		_ when NetTillerStandaloneRules.HasEngineSegment(referenced) => ", a Workflow or DTFx project",
		_ => string.Empty,
	};

	private static string DescribeForUmbrella(string referenced) => referenced switch
	{
		PROFILES_NAME => ", the profiles package that only the vendor projects reference",
		_ when IsTextExtractProject(referenced) => ", a TextExtract project",
		_ when NetTillerStandaloneRules.IsProtocolProject(referenced) => ", a protocol package",
		_ when NetTillerStandaloneRules.HasEngineSegment(referenced) => ", a Workflow or DTFx project",
		_ => string.Empty,
	};

	// A whole dot-separated segment, so NetTiller.Templates.TextExtract and TextExtract count and NetTiller.TextExtractLike does not.
	private static bool IsTextExtractProject(string name) =>
		name.Split('.').Contains(TEXT_EXTRACT_SEGMENT, StringComparer.Ordinal);
}
