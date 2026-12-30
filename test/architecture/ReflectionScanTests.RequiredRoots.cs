// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class ReflectionScanTests
{
	/// <summary>
	/// Control: a scan that found no file below Core, below the approval, below the audit chain, below the deny lists, below the policy engine, below Health, below Inventory, below Leasing, below Management, below Profiles, below Protocol, below Resilience or below Testing is itself a finding, so the rule cannot pass on an
	/// empty set, while a missing optional root is not.
	/// </summary>
	[Fact]
	public void FindEmptyRequiredRoots_WithAnEmptyRoot_ShouldFlagOnlyThatRoot()
	{
		// Arrange
		string[] complete = ["src/nettiller/Core/A.cs", "src/nettiller/Management/Archive/M.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/Health/H.cs", "src/nettiller/Inventory/V.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/Testing/T.cs"];
		string[] withoutInventory = ["src/nettiller/Core/A.cs", "src/nettiller/Management/Archive/M.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/Health/H.cs", "src/nettiller/InventoryLike/W.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/Testing/T.cs"];
		string[] withoutManagement = ["src/nettiller/Core/A.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/Health/H.cs", "src/nettiller/Inventory/V.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/Testing/T.cs"];
		string[] withoutProtocol = ["src/nettiller/Core/A.cs", "src/nettiller/Management/Archive/M.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/Health/H.cs", "src/nettiller/Inventory/V.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/ProtocolLike/C.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/Testing/T.cs"];
		string[] withoutProfiles = ["src/nettiller/Core/A.cs", "src/nettiller/Management/Archive/M.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/Health/H.cs", "src/nettiller/Inventory/V.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/ProfilesLike/E.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/Testing/T.cs"];
		string[] withoutLeasing = ["src/nettiller/Core/A.cs", "src/nettiller/Management/Archive/M.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/Health/H.cs", "src/nettiller/Inventory/V.cs", "src/nettiller/LeasingLike/G.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/Testing/T.cs"];
		string[] withoutResilience = ["src/nettiller/Core/A.cs", "src/nettiller/Management/Archive/M.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/Health/H.cs", "src/nettiller/Inventory/V.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/ResilienceLike/S.cs", "src/nettiller/Testing/T.cs"];
		string[] withoutTesting = ["src/nettiller/Core/A.cs", "src/nettiller/Management/Archive/M.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/Health/H.cs", "src/nettiller/Inventory/V.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/TestingLike/X.cs"];
		string[] withoutApproval = ["src/nettiller/Core/A.cs", "src/nettiller/Management/Archive/M.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/GovernanceLike/Approval/G.cs", "src/nettiller/Governance/ApprovalLike/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Health/H.cs", "src/nettiller/Inventory/V.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/Testing/T.cs"];
		string[] withoutAuditChain = ["src/nettiller/Core/A.cs", "src/nettiller/Management/Archive/M.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/GovernanceLike/AuditChain/G.cs", "src/nettiller/Governance/AuditChainLike/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Health/H.cs", "src/nettiller/Inventory/V.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/Testing/T.cs"];
		string[] withoutDenyLists = ["src/nettiller/Core/A.cs", "src/nettiller/Management/Archive/M.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/GovernanceLike/DenyLists/G.cs", "src/nettiller/Governance/DenyListsLike/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Health/H.cs", "src/nettiller/Inventory/V.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/Testing/T.cs"];
		string[] withoutPolicyEngine = ["src/nettiller/Core/A.cs", "src/nettiller/Management/Archive/M.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/GovernanceLike/PolicyEngine/G.cs", "src/nettiller/Governance/PolicyEngineLike/G.cs", "src/nettiller/Health/H.cs", "src/nettiller/Inventory/V.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/Testing/T.cs"];
		string[] withoutHealth = ["src/nettiller/Core/A.cs", "src/nettiller/Management/Archive/M.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/HealthLike/I.cs", "src/nettiller/Inventory/V.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/Testing/T.cs"];

		// Act
		IReadOnlyList<SourceViolation> forComplete = ReflectionRules.FindEmptyRequiredRoots(complete);
		IReadOnlyList<SourceViolation> forWithoutProtocol = ReflectionRules.FindEmptyRequiredRoots(withoutProtocol);
		IReadOnlyList<SourceViolation> forWithoutProfiles = ReflectionRules.FindEmptyRequiredRoots(withoutProfiles);
		IReadOnlyList<SourceViolation> forWithoutLeasing = ReflectionRules.FindEmptyRequiredRoots(withoutLeasing);
		IReadOnlyList<SourceViolation> forWithoutManagement = ReflectionRules.FindEmptyRequiredRoots(withoutManagement);
		IReadOnlyList<SourceViolation> forWithoutHealth = ReflectionRules.FindEmptyRequiredRoots(withoutHealth);
		IReadOnlyList<SourceViolation> forWithoutInventory = ReflectionRules.FindEmptyRequiredRoots(withoutInventory);
		IReadOnlyList<SourceViolation> forWithoutApproval = ReflectionRules.FindEmptyRequiredRoots(withoutApproval);
		IReadOnlyList<SourceViolation> forWithoutAuditChain = ReflectionRules.FindEmptyRequiredRoots(withoutAuditChain);
		IReadOnlyList<SourceViolation> forWithoutDenyLists = ReflectionRules.FindEmptyRequiredRoots(withoutDenyLists);
		IReadOnlyList<SourceViolation> forWithoutPolicyEngine = ReflectionRules.FindEmptyRequiredRoots(withoutPolicyEngine);
		IReadOnlyList<SourceViolation> forWithoutResilience = ReflectionRules.FindEmptyRequiredRoots(withoutResilience);
		IReadOnlyList<SourceViolation> forWithoutTesting = ReflectionRules.FindEmptyRequiredRoots(withoutTesting);
		IReadOnlyList<SourceViolation> forNothing = ReflectionRules.FindEmptyRequiredRoots([]);

		// Assert
		Assert.Empty(forComplete);
		Assert.Equal("src/nettiller/Protocol", Assert.Single(forWithoutProtocol).File);
		Assert.Equal("src/nettiller/Profiles", Assert.Single(forWithoutProfiles).File);
		Assert.Equal("src/nettiller/Leasing", Assert.Single(forWithoutLeasing).File);
		Assert.Equal("src/nettiller/Management", Assert.Single(forWithoutManagement).File);
		Assert.Equal("src/nettiller/Health", Assert.Single(forWithoutHealth).File);
		Assert.Equal("src/nettiller/Inventory", Assert.Single(forWithoutInventory).File);
		Assert.Equal("src/nettiller/Governance/Approval", Assert.Single(forWithoutApproval).File);
		Assert.Equal("src/nettiller/Governance/AuditChain", Assert.Single(forWithoutAuditChain).File);
		Assert.Equal("src/nettiller/Governance/DenyLists", Assert.Single(forWithoutDenyLists).File);
		Assert.Equal("src/nettiller/Governance/PolicyEngine", Assert.Single(forWithoutPolicyEngine).File);
		Assert.Equal("src/nettiller/Resilience", Assert.Single(forWithoutResilience).File);
		Assert.Equal("src/nettiller/Testing", Assert.Single(forWithoutTesting).File);
		Assert.Equal(ReflectionRules.RequiredRoots.Length, forNothing.Count);
		Assert.DoesNotContain(ReflectionRules.RequiredRoots, static root => ReflectionRules.OptionalRoots.Contains(root));
	}

	/// <summary>
	/// Control: the folder of the drivers is an optional root while no vendor project has moved in (an absent folder is not a finding) and a required root from then on (an absent folder is the finding that the rule would pass on an empty
	/// set); a folder that holds a file satisfies it either way, and a look-alike folder does not. The roots of the other libraries and the text-extraction engine are the same in both states, and the shipped sets hold the folder exactly once.
	/// </summary>
	[Fact]
	public void FindEmptyRequiredRoots_OnTheDriversRoot_ShouldFlagItOnlyWhenItIsRequired()
	{
		// Arrange
		string[] without = ["src/nettiller/Core/A.cs", "src/nettiller/Management/Archive/M.cs", "src/nettiller/Governance/Approval/G.cs", "src/nettiller/Governance/AuditChain/G.cs", "src/nettiller/Governance/DenyLists/G.cs", "src/nettiller/Governance/PolicyEngine/G.cs", "src/nettiller/Health/H.cs", "src/nettiller/Inventory/V.cs", "src/nettiller/Leasing/InMemory/F.cs", "src/nettiller/Profiles/Port/D.cs", "src/nettiller/Protocol/Ssh/B.cs", "src/nettiller/Resilience/R.cs", "src/nettiller/Testing/T.cs"];
		string[] with = [.. without, "src/nettiller/Drivers/Acme/AcmeDriver.cs"];
		string[] lookAlike = [.. without, "src/nettiller/DriversLike/X.cs"];

		// Act
		IReadOnlyList<SourceViolation> optionalAndAbsent = ReflectionRules.FindEmptyRequiredRoots(without, ReflectionRules.RequiredRootsFor(driversRootRequired: false));
		IReadOnlyList<SourceViolation> requiredAndAbsent = ReflectionRules.FindEmptyRequiredRoots(without, ReflectionRules.RequiredRootsFor(driversRootRequired: true));
		IReadOnlyList<SourceViolation> requiredAndLookAlike = ReflectionRules.FindEmptyRequiredRoots(lookAlike, ReflectionRules.RequiredRootsFor(driversRootRequired: true));
		IReadOnlyList<SourceViolation> requiredAndPresent = ReflectionRules.FindEmptyRequiredRoots(with, ReflectionRules.RequiredRootsFor(driversRootRequired: true));

		// Assert
		Assert.Empty(optionalAndAbsent);
		Assert.Equal("src/nettiller/Drivers", Assert.Single(requiredAndAbsent).File);
		Assert.Equal("src/nettiller/Drivers", Assert.Single(requiredAndLookAlike).File);
		Assert.Empty(requiredAndPresent);
		Assert.Equal(["src/nettiller/Core", "src/nettiller/Governance/Approval", "src/nettiller/Governance/AuditChain", "src/nettiller/Governance/DenyLists", "src/nettiller/Governance/PolicyEngine", "src/nettiller/Health", "src/nettiller/Inventory", "src/nettiller/Leasing", "src/nettiller/Management", "src/nettiller/Profiles", "src/nettiller/Protocol", "src/nettiller/Resilience", "src/nettiller/Testing"], ReflectionRules.RequiredRootsFor(driversRootRequired: false));
		Assert.Equal(["src/nettiller/Core", "src/nettiller/Governance/Approval", "src/nettiller/Governance/AuditChain", "src/nettiller/Governance/DenyLists", "src/nettiller/Governance/PolicyEngine", "src/nettiller/Health", "src/nettiller/Inventory", "src/nettiller/Leasing", "src/nettiller/Management", "src/nettiller/Profiles", "src/nettiller/Protocol", "src/nettiller/Resilience", "src/nettiller/Testing", "src/nettiller/Drivers"], ReflectionRules.RequiredRootsFor(driversRootRequired: true));
		Assert.Equal(["src/foundation/TextExtract", "src/foundation/Lode", "src/nettiller/Drivers"], ReflectionRules.OptionalRootsFor(driversRootRequired: false));
		Assert.Equal(["src/foundation/TextExtract", "src/foundation/Lode"], ReflectionRules.OptionalRootsFor(driversRootRequired: true));
		Assert.Single(ReflectionRules.RequiredRoots.Concat(ReflectionRules.OptionalRoots), static root => string.Equals(root, "src/nettiller/Drivers", StringComparison.Ordinal));
	}

	/// <summary>
	/// Control: the folder of the drivers is scanned whichever state it is in, so a reflection call seeded in a file of the umbrella package or of a vendor project is a finding with the file, the line and the rule, while the same call in a
	/// folder that only starts like it is not.
	/// </summary>
	/// <param name="path">The repository-relative path that the sample claims to have.</param>
	[Theory]
	[InlineData("src/nettiller/Drivers/UmbrellaDriverExtensions.cs")]
	[InlineData("src/nettiller/Drivers/Acme/AcmeDriver.cs")]
	[InlineData("src/nettiller/Drivers/Acme/Internal/Detection/AcmeSignatures.cs")]
	public void Rule_ShouldFlagAReflectionCallSeededBelowTheDriversFolder(string path)
	{
		// Arrange
		const string SOURCE = "namespace X;\r\n\r\ninternal static class Sample\r\n{\r\n\tprivate static object Run(Type t) => Activator.CreateInstance(t)!;\r\n}\r\n";
		CSharpSourceFile seeded = CSharpSourceFile.Parse(path, SOURCE);
		CSharpSourceFile lookAlike = CSharpSourceFile.Parse("src/nettiller/DriversLike/Sample.cs", SOURCE);

		// Act
		IReadOnlyList<string> scanned = ReflectionRules.SelectScanned([seeded.RelativePath, lookAlike.RelativePath]);
		List<SourceViolation> violations =
		[
			.. new[] { seeded, lookAlike }
				.Where(file => scanned.Contains(file.RelativePath, StringComparer.Ordinal))
				.SelectMany(file => ReflectionRules.ScanSource(file, ReflectionRules.Allowances)),
		];

		// Assert
		Assert.Equal([path], scanned);
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(path, violation.File);
		Assert.Equal(5, violation.Line);
		Assert.Equal("reflection activator", violation.Rule);
	}

	/// <summary>
	/// Verifies that the scan takes a C# source of every vendor driver project that the tree holds (the vendors are found by name, and their number, eleven, is pinned), so a vendor project that moved out of the scanned folder of the drivers cannot escape the rule.
	/// </summary>
	[Fact]
	public void ReflectionScope_ShouldHoldASourceOfEveryVendorDriverProject()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		(Dictionary<string, CSharpSourceFile> sources, _) = LoadScope(graph.RepositoryRoot);
		List<ProjectNode> vendors = VendorDriverRules.FindVendors(graph);

		// Act
		IReadOnlyList<string> unscanned = ReflectionRules.FindVendorsWithoutScannedSource(vendors, sources.Keys);

		// Assert
		Assert.Equal(11, vendors.Count);
		Assert.True(unscanned.Count == 0, ViolationMessage.Describe("Vendor driver projects without a scanned source", unscanned));
	}

	/// <summary>
	/// Control: a vendor project whose folder holds no file that the scan takes is a finding, in the order of the vendors: one that moved out of the folder of the drivers, one whose only files lie in a folder that just starts like its own and one whose
	/// files all lie below a folder that holds an engine project, which the scan skips.
	/// </summary>
	[Fact]
	public void FindVendorsWithoutScannedSource_ShouldFlagAVendorWithoutAScannedFile()
	{
		// Arrange
		ProjectNode moved = Vendor("NetTiller.Drivers.Zed", "src/nettiller/Elsewhere/Zed/NetTiller.Drivers.Zed.csproj");
		ProjectNode lookAlike = Vendor("NetTiller.Drivers.Beta", "src/nettiller/Drivers/Beta/NetTiller.Drivers.Beta.csproj");
		ProjectNode engineOnly = Vendor("NetTiller.Drivers.Gamma", "src/nettiller/Drivers/Gamma/NetTiller.Drivers.Gamma.csproj");
		string[] tree =
		[
			"src/nettiller/Elsewhere/Zed/ZedDriver.cs",
			"src/nettiller/Drivers/BetaLike/BetaDriver.cs",
			"src/nettiller/Drivers/Gamma/Workflow/NetTiller.Drivers.Gamma.Workflow.csproj",
			"src/nettiller/Drivers/Gamma/Workflow/GammaStep.cs",
		];
		string[] scanned = [.. ReflectionRules.SelectScanned(tree).Where(static path => path.EndsWith(".cs", StringComparison.Ordinal))];

		// Act
		IReadOnlyList<string> unscanned = ReflectionRules.FindVendorsWithoutScannedSource([moved, lookAlike, engineOnly], scanned);

		// Assert
		Assert.Equal(["NetTiller.Drivers.Zed", "NetTiller.Drivers.Beta", "NetTiller.Drivers.Gamma"], unscanned);
	}

	/// <summary>
	/// Control: a vendor with a scanned file at any depth below its folder is not a finding, and no vendor is no finding.
	/// </summary>
	[Fact]
	public void FindVendorsWithoutScannedSource_ShouldAcceptAVendorWithAScannedFileAndNoVendor()
	{
		// Arrange
		ProjectNode deep = Vendor("NetTiller.Drivers.Acme", "src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj");
		ProjectNode flat = Vendor("NetTiller.Drivers.Beta", "src/nettiller/Drivers/Beta/NetTiller.Drivers.Beta.csproj");
		string[] scanned = ["src/nettiller/Drivers/Acme/Internal/Detection/AcmeSignatures.cs", "src/nettiller/Drivers/Beta/BetaDriver.cs"];

		// Act
		IReadOnlyList<string> forBoth = ReflectionRules.FindVendorsWithoutScannedSource([deep, flat], scanned);
		IReadOnlyList<string> forNone = ReflectionRules.FindVendorsWithoutScannedSource([], scanned);

		// Assert
		Assert.Empty(forBoth);
		Assert.Empty(forNone);
	}
}
