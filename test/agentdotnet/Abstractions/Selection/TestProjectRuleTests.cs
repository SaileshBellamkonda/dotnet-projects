// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Selection;

/// <summary>
/// Tests for <see cref="TestProjectRule"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TestProjectRuleTests
{
	[Theory]
	[InlineData("true", "", true)]
	[InlineData("", "true", true)]
	[InlineData("True", null, true)]
	[InlineData(null, "TRUE", true)]
	[InlineData("false", "true", true)]
	[InlineData("false", "false", false)]
	[InlineData("", "", false)]
	[InlineData(null, null, false)]
	[InlineData("yes", "1", false)]
	public void IsTestProject_PropertyValues_AreRead(string? isTestProject, string? isTestingPlatformApplication, bool expected) => Assert.Equal(expected, TestProjectRule.IsTestProject(isTestProject, isTestingPlatformApplication));
}
