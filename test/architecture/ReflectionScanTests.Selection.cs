// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public sealed partial class ReflectionScanTests
{
	/// <summary>
	/// Control: the files below a folder that holds the project of an engine layer (a project with a <c>Workflow</c> or <c>DTFx</c> name segment), at any depth below a scanned root, are outside the scope (the engine-facing layers of a pack
	/// read the attributes of the engine's contracts), and every other file below a root is inside it: a plain source folder named like an engine, a folder or a project name that only starts like an engine or spells it in another case, a
	/// file named like one, and both kinds of root, the required ones and the optional one. A path outside the roots is outside the scope, a root-like folder name included.
	/// </summary>
	/// <param name="path">The repository-relative path.</param>
	/// <param name="scanned">Whether the rule scans the path.</param>
	[Theory]
	[InlineData("src/nettiller/Core/NetTiller.Core.csproj", true)]
	[InlineData("src/nettiller/Core/Sample.cs", true)]
	[InlineData("src/nettiller/Core/Engine/DTFx/X.cs", true)]
	[InlineData("src/nettiller/Core/Deep/Workflow/Y.cs", true)]
	[InlineData("src/nettiller/CoreLike/x.cs", false)]
	[InlineData("src/nettiller/Protocol/NetConf/NetTiller.Protocol.NetConf.csproj", true)]
	[InlineData("src/nettiller/Protocol/NetConf/Client.cs", true)]
	[InlineData("src/nettiller/Protocol/NetConf/Wire/Sample.cs", true)]
	[InlineData("src/nettiller/Protocol/NetConf/Workflow/NetTiller.Protocol.NetConf.Workflow.csproj", false)]
	[InlineData("src/nettiller/Protocol/NetConf/Workflow/Body.cs", false)]
	[InlineData("src/nettiller/Protocol/NetConf/Workflow/Steps/Sample.cs", false)]
	[InlineData("src/nettiller/Protocol/NetConf/DTFx/Activities/NetTiller.Protocol.NetConf.DTFx.Activities.csproj", false)]
	[InlineData("src/nettiller/Protocol/NetConf/DTFx/Activities/Sample.cs", false)]
	[InlineData("src/nettiller/Protocol/NetConf/DTFx/Activities/Internal/Deep.cs", false)]
	[InlineData("src/nettiller/Protocol/NetConf/DTFx/Loose.cs", true)]
	[InlineData("src/nettiller/Protocol/NetConf/WorkflowLike/Sample.cs", true)]
	[InlineData("src/nettiller/Protocol/NetConf/workflow/NetTiller.Protocol.NetConf.workflow.csproj", true)]
	[InlineData("src/nettiller/Protocol/NetConf/workflow/Sample.cs", true)]
	[InlineData("src/nettiller/Protocol/WorkflowTools/NetTiller.Protocol.WorkflowTools.csproj", true)]
	[InlineData("src/nettiller/Protocol/WorkflowTools/Sample.cs", true)]
	[InlineData("src/nettiller/Protocol/Workflow", true)]
	[InlineData("src/nettiller/Protocol/Upper/NetTiller.Protocol.Upper.Workflow.CSPROJ", false)]
	[InlineData("src/nettiller/Protocol/Upper/Sample.cs", false)]
	[InlineData("src/nettiller/Drivers/UmbrellaDriverExtensions.cs", true)]
	[InlineData("src/nettiller/Drivers/NetTiller.Drivers.csproj", true)]
	[InlineData("src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj", true)]
	[InlineData("src/nettiller/Drivers/Acme/Detection/AcmeSignatures.cs", true)]
	[InlineData("src/nettiller/DriversLike/Sample.cs", false)]
	[InlineData("src/nettiller/Drivers", false)]
	[InlineData("src/nettiller/Leasing/InMemory/F.cs", true)]
	[InlineData("src/nettiller/Profiles/Port/D.cs", true)]
	[InlineData("src/nettiller/Testing/T.cs", true)]
	[InlineData("src/nettiller/Testing/NetTiller.Testing.csproj", true)]
	[InlineData("src/nettiller/TestingLike/X.cs", false)]
	[InlineData("src/foundation/TextExtract/Parsing/Sample.cs", true)]
	[InlineData("src/foundation/TextExtractLike/Sample.cs", false)]
	[InlineData("src/nettiller/Templates/TextExtract/Sample.cs", false)]
	[InlineData("src/nettiller/Workflow/Steps/Sample.cs", false)]
	[InlineData("src/foundation/Lode/Sample.cs", true)]
	[InlineData("src/foundation/Lode/Lode.csproj", true)]
	[InlineData("src/foundation/Lode/Expressions/Sample.cs", true)]
	[InlineData("src/foundation/Lode/Generators/Sample.cs", false)]
	[InlineData("src/foundation/Lode/Schema/Sample.cs", true)]
	[InlineData("src/foundation/Lode/AspNetCore/Sample.cs", false)]
	[InlineData("src/foundation/Lode/Http/Sample.cs", false)]
	[InlineData("src/foundation/Lode/HttpLike/Sample.cs", true)]
	[InlineData("src/foundation/LodeLike/Sample.cs", false)]
	public void SelectScanned_ShouldSkipTheFoldersOfEngineLayersBelowAScannedRootOnly(string path, bool scanned)
	{
		// Arrange
		string[] tree =
		[
			"src/nettiller/Core/NetTiller.Core.csproj",
			"src/nettiller/Core/Sample.cs",
			"src/nettiller/Core/Engine/DTFx/X.cs",
			"src/nettiller/Core/Deep/Workflow/Y.cs",
			"src/nettiller/CoreLike/x.cs",
			"src/nettiller/Protocol/NetConf/NetTiller.Protocol.NetConf.csproj",
			"src/nettiller/Protocol/NetConf/Client.cs",
			"src/nettiller/Protocol/NetConf/Wire/Sample.cs",
			"src/nettiller/Protocol/NetConf/Workflow/NetTiller.Protocol.NetConf.Workflow.csproj",
			"src/nettiller/Protocol/NetConf/Workflow/Body.cs",
			"src/nettiller/Protocol/NetConf/Workflow/Steps/Sample.cs",
			"src/nettiller/Protocol/NetConf/DTFx/Activities/NetTiller.Protocol.NetConf.DTFx.Activities.csproj",
			"src/nettiller/Protocol/NetConf/DTFx/Activities/Sample.cs",
			"src/nettiller/Protocol/NetConf/DTFx/Activities/Internal/Deep.cs",
			"src/nettiller/Protocol/NetConf/DTFx/Loose.cs",
			"src/nettiller/Protocol/NetConf/WorkflowLike/Sample.cs",
			"src/nettiller/Protocol/NetConf/workflow/NetTiller.Protocol.NetConf.workflow.csproj",
			"src/nettiller/Protocol/NetConf/workflow/Sample.cs",
			"src/nettiller/Protocol/WorkflowTools/NetTiller.Protocol.WorkflowTools.csproj",
			"src/nettiller/Protocol/WorkflowTools/Sample.cs",
			"src/nettiller/Protocol/Workflow",
			"src/nettiller/Protocol/Upper/NetTiller.Protocol.Upper.Workflow.CSPROJ",
			"src/nettiller/Protocol/Upper/Sample.cs",
			"src/nettiller/Drivers/UmbrellaDriverExtensions.cs",
			"src/nettiller/Drivers/NetTiller.Drivers.csproj",
			"src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj",
			"src/nettiller/Drivers/Acme/Detection/AcmeSignatures.cs",
			"src/nettiller/DriversLike/Sample.cs",
			"src/nettiller/Drivers",
			"src/nettiller/Leasing/InMemory/F.cs",
			"src/nettiller/Profiles/Port/D.cs",
			"src/nettiller/Testing/T.cs",
			"src/nettiller/Testing/NetTiller.Testing.csproj",
			"src/nettiller/TestingLike/X.cs",
			"src/foundation/TextExtract/Parsing/Sample.cs",
			"src/foundation/TextExtractLike/Sample.cs",
			"src/nettiller/Templates/TextExtract/Sample.cs",
			"src/nettiller/Workflow/Steps/Sample.cs",
			"src/foundation/Lode/Sample.cs",
			"src/foundation/Lode/Lode.csproj",
			"src/foundation/Lode/Expressions/Sample.cs",
			"src/foundation/Lode/Generators/Sample.cs",
			"src/foundation/Lode/Schema/Sample.cs",
			"src/foundation/Lode/AspNetCore/Sample.cs",
			"src/foundation/Lode/Http/Sample.cs",
			"src/foundation/Lode/HttpLike/Sample.cs",
			"src/foundation/LodeLike/Sample.cs",
		];

		// Act
		IReadOnlyList<string> result = ReflectionRules.SelectScanned(tree);

		// Assert
		Assert.Equal(scanned, result.Contains(path, StringComparer.Ordinal));
	}

	/// <summary>
	/// Control: a reflection call in a protocol-pack satellite below a <c>Workflow</c> folder that holds an engine project is not a finding of the scan (the file and the project file of the satellite are outside the scope),
	/// and the same call beside the pack core is.
	/// </summary>
	[Fact]
	public void Rule_ShouldFlagTheSamePackCoreCallButNotTheSatelliteOne()
	{
		// Arrange
		const string SOURCE = "namespace X;\r\ninternal static class S { static object? A(Type t) => t.GetCustomAttribute(typeof(object)); }\r\n";
		CSharpSourceFile satellite = CSharpSourceFile.Parse("src/nettiller/Protocol/NetConf/Workflow/Steps/Sample.cs", SOURCE);
		CSharpSourceFile core = CSharpSourceFile.Parse("src/nettiller/Protocol/NetConf/Sample.cs", SOURCE);
		string[] tree = [satellite.RelativePath, "src/nettiller/Protocol/NetConf/Workflow/Steps/NetTiller.Protocol.NetConf.Workflow.Steps.csproj", core.RelativePath];

		// Act
		IReadOnlyList<string> scanned = ReflectionRules.SelectScanned(tree);
		List<SourceViolation> violations =
		[
			.. new[] { satellite, core }
				.Where(file => scanned.Contains(file.RelativePath, StringComparer.Ordinal))
				.SelectMany(file => ReflectionRules.ScanSource(file, ReflectionRules.Allowances)),
		];

		// Assert
		Assert.Equal(["src/nettiller/Protocol/NetConf/Sample.cs"], scanned);
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("src/nettiller/Protocol/NetConf/Sample.cs", violation.File);
		Assert.Equal("reflection member-lookup", violation.Rule);
	}

	/// <summary>
	/// Control: the folder of the policy engine project is scanned with everything below it, while a folder that only starts like it, a folder of the same name elsewhere that no root covers and the folder that holds the projects are not;
	/// the same name below Core is scanned because Core is a root.
	/// </summary>
	[Fact]
	public void SelectScanned_ShouldScanTheFolderOfThePolicyEngineProjectAndNotALookAlike()
	{
		// Arrange
		string[] paths =
		[
			"src/nettiller/Governance/PolicyEngine/A.cs",
			"src/nettiller/Governance/PolicyEngine/Internal/B.cs",
			"src/nettiller/Governance/PolicyEngineLike/C.cs",
			"src/nettiller/Governance/D.cs",
			"src/nettiller/GovernanceLike/PolicyEngine/F.cs",
			"src/nettiller/Core/Governance/PolicyEngine/E.cs",
		];

		// Act
		IReadOnlyList<string> scanned = ReflectionRules.SelectScanned(paths);

		// Assert
		Assert.Equal(["src/nettiller/Governance/PolicyEngine/A.cs", "src/nettiller/Governance/PolicyEngine/Internal/B.cs", "src/nettiller/Core/Governance/PolicyEngine/E.cs"], scanned);
	}

	/// <summary>
	/// Control: the folder of the approval project is scanned with everything below it, while a folder that only starts like it, a folder of the same name elsewhere that no root covers and the folder that holds the projects are not;
	/// the same name below Core is scanned because Core is a root.
	/// </summary>
	[Fact]
	public void SelectScanned_ShouldScanTheFolderOfTheApprovalProjectAndNotALookAlike()
	{
		// Arrange
		string[] paths =
		[
			"src/nettiller/Governance/Approval/A.cs",
			"src/nettiller/Governance/Approval/Internal/B.cs",
			"src/nettiller/Governance/ApprovalLike/C.cs",
			"src/nettiller/Governance/D.cs",
			"src/nettiller/GovernanceLike/Approval/F.cs",
			"src/nettiller/Core/Governance/Approval/E.cs",
		];

		// Act
		IReadOnlyList<string> scanned = ReflectionRules.SelectScanned(paths);

		// Assert
		Assert.Equal(["src/nettiller/Governance/Approval/A.cs", "src/nettiller/Governance/Approval/Internal/B.cs", "src/nettiller/Core/Governance/Approval/E.cs"], scanned);
	}

	/// <summary>
	/// Control: the folder of the audit chain project is scanned with everything below it, while a folder that only starts like it, a folder of the same name elsewhere that no root covers and the folder that holds the projects are not;
	/// the same name below Core is scanned because Core is a root.
	/// </summary>
	[Fact]
	public void SelectScanned_ShouldScanTheFolderOfTheAuditChainProjectAndNotALookAlike()
	{
		// Arrange
		string[] paths =
		[
			"src/nettiller/Governance/AuditChain/A.cs",
			"src/nettiller/Governance/AuditChain/Internal/B.cs",
			"src/nettiller/Governance/AuditChainLike/C.cs",
			"src/nettiller/Governance/D.cs",
			"src/nettiller/GovernanceLike/AuditChain/F.cs",
			"src/nettiller/Core/Governance/AuditChain/E.cs",
		];

		// Act
		IReadOnlyList<string> scanned = ReflectionRules.SelectScanned(paths);

		// Assert
		Assert.Equal(["src/nettiller/Governance/AuditChain/A.cs", "src/nettiller/Governance/AuditChain/Internal/B.cs", "src/nettiller/Core/Governance/AuditChain/E.cs"], scanned);
	}

	/// <summary>
	/// Control: the folder of the deny lists project is scanned with everything below it, while a folder that only starts like it, a folder of the same name elsewhere that no root covers and the folder that holds the projects are not;
	/// the same name below Core is scanned because Core is a root.
	/// </summary>
	[Fact]
	public void SelectScanned_ShouldScanTheFolderOfTheDenyListsProjectAndNotALookAlike()
	{
		// Arrange
		string[] paths =
		[
			"src/nettiller/Governance/DenyLists/A.cs",
			"src/nettiller/Governance/DenyLists/Internal/B.cs",
			"src/nettiller/Governance/DenyListsLike/C.cs",
			"src/nettiller/Governance/D.cs",
			"src/nettiller/GovernanceLike/DenyLists/F.cs",
			"src/nettiller/Core/Governance/DenyLists/E.cs",
		];

		// Act
		IReadOnlyList<string> scanned = ReflectionRules.SelectScanned(paths);

		// Assert
		Assert.Equal(["src/nettiller/Governance/DenyLists/A.cs", "src/nettiller/Governance/DenyLists/Internal/B.cs", "src/nettiller/Core/Governance/DenyLists/E.cs"], scanned);
	}
}
