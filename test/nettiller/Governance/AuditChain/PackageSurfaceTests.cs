// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// Tests of what the audit chain package is made of: the packages and projects its restore resolved for it (read from the dependency file of this test's build output), the internals it grants, and the trimming and AOT claims
/// its assembly carries.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PackageSurfaceTests
{
	private const string PACKAGE_ASSEMBLY = "GoldBull.NetTiller.Governance.AuditChain";

	/// <summary>
	/// Verifies that the package depends on the core and on nothing else: no package of its own and no other governance project.
	/// </summary>
	[Fact]
	public void Package_ShouldResolveOnlyTheCore()
	{
		// Arrange
		string dependencyFile = Path.Combine(AppContext.BaseDirectory, $"{typeof(PackageSurfaceTests).Assembly.GetName().Name}.deps.json");
		using JsonDocument document = JsonDocument.Parse(File.ReadAllText(dependencyFile));

		// Act
		JsonElement target = document.RootElement.GetProperty("targets").EnumerateObject().Single().Value;
		JsonProperty package = target.EnumerateObject().Single(static library => library.Name.StartsWith(PACKAGE_ASSEMBLY + "/", StringComparison.Ordinal));
		string[] dependencies = [.. package.Value.GetProperty("dependencies").EnumerateObject().Select(static dependency => dependency.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["GoldBull.NetTiller.Core"], dependencies);
	}

	/// <summary>
	/// Verifies that the assembly grants its internals to the test project of the package and to no one else.
	/// </summary>
	[Fact]
	public void Assembly_ShouldGrantItsInternalsToItsOwnTestProjectOnly()
	{
		// Arrange
		Assembly assembly = typeof(AuditChainOptions).Assembly;

		// Act
		string[] grants = [.. assembly.GetCustomAttributes<InternalsVisibleToAttribute>().Select(static grant => grant.AssemblyName).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["GoldBull.NetTiller.Governance.AuditChain.Tests"], grants);
	}

	/// <summary>
	/// Verifies that the public surface of the package is exactly these seven types, so that the sink, the record and the registrations stay internal and nothing is made public by accident.
	/// </summary>
	[Fact]
	public void Assembly_ShouldExportExactlyTheSevenTypesOfItsSurface()
	{
		// Arrange
		Assembly assembly = typeof(AuditChainOptions).Assembly;

		// Act
		string[] exported = [.. assembly.GetExportedTypes().Select(static type => type.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["AuditChainBuilderExtensions", "AuditChainFailure", "AuditChainHead", "AuditChainOptions", "AuditChainVerification", "AuditChainVerifier", "IAuditChainStatus"], exported);
	}

	/// <summary>
	/// Verifies that the assembly is named after the package and claims to be trimmable and AOT-compatible.
	/// </summary>
	[Fact]
	public void Assembly_ShouldBeNamedAfterThePackageAndClaimToBeTrimmableAndAotCompatible()
	{
		// Arrange
		Assembly assembly = typeof(AuditChainOptions).Assembly;

		// Act
		string[] claims = [.. assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Select(static metadata => metadata.Key).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal("GoldBull.NetTiller.Governance.AuditChain", assembly.GetName().Name);
		Assert.Contains("IsTrimmable", claims);
		Assert.Contains("IsAotCompatible", claims);
	}
}
