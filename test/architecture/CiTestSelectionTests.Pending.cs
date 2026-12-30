// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>Every run of an SSH test project leaves out the cases that are not implemented yet.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class CiPendingSelectionTests
{
	private const string SSH_PROJECT = "test/ssh/Client/Ssh.Client.Tests.csproj";

	/// <summary>Verifies that every SSH run of the real config excludes the pending cases.</summary>
	[Fact]
	public void SshRuns_OfTheRealConfig_LeaveOutThePendingCases()
	{
		CiConfig config = CiConfig.Read();

		List<string> violations = CiTestSelectionRules.FindPendingViolations(config);

		Assert.Contains(config.Runs, static pair => pair.Run.Project is { } project && CiTestSelectionRules.IsSshTestProject(project));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("SSH test runs that run the pending cases", violations));
	}

	/// <summary>Verifies which filters pass.</summary>
	/// <param name="project">The project of the run.</param>
	/// <param name="filter">The filter of the run.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData(SSH_PROJECT, "", 1)]
	[InlineData(SSH_PROJECT, "--filter-not-trait Category=Docker", 1)]
	[InlineData(SSH_PROJECT, "--filter-trait Category=Pending", 1)]
	[InlineData(SSH_PROJECT, "--filter-not-trait \"Category=Pending\"", 1)]
	[InlineData(SSH_PROJECT, "--filter-not-trait Category=Docker Category=Pending", 1)]
	[InlineData("test/apps/Cli/Ssh/Apps.Cli.Ssh.Tests.csproj", "", 1)]
	[InlineData(SSH_PROJECT, "--filter-not-trait Category=Pending", 0)]
	[InlineData(SSH_PROJECT, "--filter-trait Category=Docker --filter-not-trait Category=Pending", 0)]
	[InlineData("test/unit/Unit.Tests.csproj", "", 0)]
	public void Rule_ReportsAnSshRunWithoutThePendingExclusion(string project, string filter, int expected)
	{
		CiConfig config = CiConfig.Parse(new JsonObject
		{
			["groups"] = new JsonArray(new JsonObject
			{
				["id"] = "test-a",
				["os"] = new JsonArray("linux"),
				["runs"] = new JsonArray(new JsonObject { ["name"] = "sample", ["title"] = "Sample", ["project"] = project, ["filter"] = filter }),
			}),
		});

		List<string> violations = CiTestSelectionRules.FindPendingViolations(config);

		Assert.Equal(expected, violations.Count);
	}
}
