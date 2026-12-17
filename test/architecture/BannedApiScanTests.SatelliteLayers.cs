// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class BannedApiScanTests
{
	/// <summary>
	/// Control: the step layer and the activity layer are scanned, so a clock read there is a finding.
	/// </summary>
	/// <param name="path">The repository-relative path that the sample claims to have.</param>
	[Theory]
	[InlineData("src/nettiller/Workflow/Steps/Internal/Sample.cs")]
	[InlineData("src/nettiller/Workflow/Steps/Sample.cs")]
	[InlineData("src/nettiller/DTFx/Activities/Internal/Sample.cs")]
	[InlineData("src/nettiller/DTFx/Activities/Sample.cs")]
	public void Rule_ShouldScanTheStepAndActivityLayers(string path)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(path, "namespace X;\r\n\r\ninternal static class Sample\r\n{\r\n\tprivate static TimeSpan Run(long start) => Stopwatch.GetElapsedTime(start);\r\n}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = BannedApiRules.Scan([file], BannedApiRules.ScannedPaths);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(path, violation.File);
		Assert.Equal(5, violation.Line);
		Assert.Equal("banned API stopwatch", violation.Rule);
	}

	/// <summary>
	/// Control: the folder of the approval project is scanned with everything below it, so a clock read there is a finding, while a folder that only starts like it and the folder that holds the governance projects are not.
	/// </summary>
	/// <param name="path">The repository-relative path that the sample claims to have.</param>
	/// <param name="scanned">Whether the path lies in a scanned folder.</param>
	[Theory]
	[InlineData("src/nettiller/Governance/Approval/Sample.cs", true)]
	[InlineData("src/nettiller/Governance/Approval/Internal/Sample.cs", true)]
	[InlineData("src/nettiller/Governance/ApprovalLike/Sample.cs", false)]
	[InlineData("src/nettiller/GovernanceLike/Approval/Sample.cs", false)]
	[InlineData("src/nettiller/Governance/Sample.cs", false)]
	public void Rule_ShouldScanTheFolderOfTheApprovalProjectAndNotALookAlike(string path, bool scanned)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(path, "namespace X;\r\n\r\ninternal static class Sample\r\n{\r\n\tprivate static TimeSpan Run(long start) => Stopwatch.GetElapsedTime(start);\r\n}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = BannedApiRules.Scan([file], BannedApiRules.ScannedPaths);

		// Assert
		Assert.Equal(scanned, violations.Count == 1);
		Assert.All(violations, violation => Assert.Equal(path, violation.File));
	}

	/// <summary>
	/// Control: the folder of the audit chain project is scanned with everything below it, so a clock read there is a finding, while a folder that only starts like it and the folder that holds the governance projects are not.
	/// </summary>
	/// <param name="path">The repository-relative path that the sample claims to have.</param>
	/// <param name="scanned">Whether the path lies in a scanned folder.</param>
	[Theory]
	[InlineData("src/nettiller/Governance/AuditChain/Sample.cs", true)]
	[InlineData("src/nettiller/Governance/AuditChain/Internal/Sample.cs", true)]
	[InlineData("src/nettiller/Governance/AuditChainLike/Sample.cs", false)]
	[InlineData("src/nettiller/GovernanceLike/AuditChain/Sample.cs", false)]
	[InlineData("src/nettiller/Governance/Sample.cs", false)]
	public void Rule_ShouldScanTheFolderOfTheAuditChainProjectAndNotALookAlike(string path, bool scanned)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(path, "namespace X;\r\n\r\ninternal static class Sample\r\n{\r\n\tprivate static TimeSpan Run(long start) => Stopwatch.GetElapsedTime(start);\r\n}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = BannedApiRules.Scan([file], BannedApiRules.ScannedPaths);

		// Assert
		Assert.Equal(scanned, violations.Count == 1);
		Assert.All(violations, violation => Assert.Equal(path, violation.File));
	}

	/// <summary>
	/// Control: the folder of the deny lists project is scanned with everything below it, so a clock read there is a finding, while a folder that only starts like it and the folder that holds the governance projects are not.
	/// </summary>
	/// <param name="path">The repository-relative path that the sample claims to have.</param>
	/// <param name="scanned">Whether the path lies in a scanned folder.</param>
	[Theory]
	[InlineData("src/nettiller/Governance/DenyLists/Sample.cs", true)]
	[InlineData("src/nettiller/Governance/DenyLists/Internal/Sample.cs", true)]
	[InlineData("src/nettiller/Governance/DenyListsLike/Sample.cs", false)]
	[InlineData("src/nettiller/GovernanceLike/DenyLists/Sample.cs", false)]
	[InlineData("src/nettiller/Governance/Sample.cs", false)]
	public void Rule_ShouldScanTheFolderOfTheDenyListsProjectAndNotALookAlike(string path, bool scanned)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(path, "namespace X;\r\n\r\ninternal static class Sample\r\n{\r\n\tprivate static TimeSpan Run(long start) => Stopwatch.GetElapsedTime(start);\r\n}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = BannedApiRules.Scan([file], BannedApiRules.ScannedPaths);

		// Assert
		Assert.Equal(scanned, violations.Count == 1);
		Assert.All(violations, violation => Assert.Equal(path, violation.File));
	}

	/// <summary>
	/// Control: the folder of the policy engine project is scanned with everything below it, so a clock read there is a finding, while a folder that only starts like it and the folder that holds the governance projects are not.
	/// </summary>
	/// <param name="path">The repository-relative path that the sample claims to have.</param>
	/// <param name="scanned">Whether the path lies in a scanned folder.</param>
	[Theory]
	[InlineData("src/nettiller/Governance/PolicyEngine/Sample.cs", true)]
	[InlineData("src/nettiller/Governance/PolicyEngine/Internal/Sample.cs", true)]
	[InlineData("src/nettiller/Governance/PolicyEngineLike/Sample.cs", false)]
	[InlineData("src/nettiller/GovernanceLike/PolicyEngine/Sample.cs", false)]
	[InlineData("src/nettiller/Governance/Sample.cs", false)]
	public void Rule_ShouldScanTheFolderOfThePolicyEngineProjectAndNotALookAlike(string path, bool scanned)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(path, "namespace X;\r\n\r\ninternal static class Sample\r\n{\r\n\tprivate static TimeSpan Run(long start) => Stopwatch.GetElapsedTime(start);\r\n}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = BannedApiRules.Scan([file], BannedApiRules.ScannedPaths);

		// Assert
		Assert.Equal(scanned, violations.Count == 1);
		Assert.All(violations, violation => Assert.Equal(path, violation.File));
	}

	/// <summary>
	/// Control: the step layer and the activity layer of a pack that is not the built-in one are scanned too, whatever the depth of the pack folder, so a clock read in a new satellite is a finding
	/// without anybody extending the list.
	/// </summary>
	/// <param name="path">The repository-relative path that the sample claims to have.</param>
	[Theory]
	[InlineData("src/nettiller/Governance/Workflow/Steps/Sample.cs")]
	[InlineData("src/nettiller/Governance/Workflow/Steps/Internal/Sample.cs")]
	[InlineData("src/nettiller/Management/State/Workflow/Steps/Sample.cs")]
	[InlineData("src/nettiller/Governance/DTFx/Activities/Sample.cs")]
	[InlineData("src/nettiller/Management/State/DTFx/Activities/Internal/Sample.cs")]
	public void Rule_ShouldScanTheStepAndActivityLayersOfAnyPack(string path)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(path, "namespace X;\r\n\r\ninternal static class Sample\r\n{\r\n\tprivate static TimeSpan Run(long start) => Stopwatch.GetElapsedTime(start);\r\n}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = BannedApiRules.Scan([file], BannedApiRules.ScannedPaths);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(path, violation.File);
		Assert.Equal("banned API stopwatch", violation.Rule);
	}

	/// <summary>
	/// Control: the other layers of a satellite, a folder whose name only starts like a layer, and a folder outside the product are not scanned, so the pattern does not reach further than the two layers.
	/// </summary>
	/// <param name="path">The repository-relative path that the sample claims to have.</param>
	[Theory]
	[InlineData("src/nettiller/Governance/Workflow/Abstractions/Sample.cs")]
	[InlineData("src/nettiller/Governance/Workflow/Sample.cs")]
	[InlineData("src/nettiller/Governance/DTFx/Sample.cs")]
	[InlineData("src/nettiller/Governance/Sample.cs")]
	[InlineData("src/nettiller/Governance/Workflows/Steps/Sample.cs")]
	[InlineData("src/nettiller/Governance/Workflow/StepsLike/Sample.cs")]
	[InlineData("src/nettiller/Governance/DTFx/ActivitiesLike/Sample.cs")]
	[InlineData("src/servicenow/Governance/Workflow/Steps/Sample.cs")]
	public void Rule_ShouldNotScanTheOtherLayersOfASatellite(string path)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(path, "namespace X;\r\n\r\ninternal static class Sample\r\n{\r\n\tprivate static TimeSpan Run(long start) => Stopwatch.GetElapsedTime(start);\r\n}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = BannedApiRules.Scan([file], BannedApiRules.ScannedPaths);

		// Assert
		Assert.Empty(violations);
	}
}
