// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The platforms that are recorded and the folder of their fixtures: the names, the device types and the commands of the scenarios are pinned, and the folder holds the two files of each platform and nothing else.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RecordedFixtureCatalogTests
{
	/// <summary>Verifies the platforms, their device types and the commands of their scenarios, with the template that parses a command where it has one.</summary>
	[Fact]
	public void Platforms_AreTheFiveRecordedOnesWithTheirScenarios()
	{
		// Arrange
		IReadOnlyList<RecordedPlatform> platforms = RecordedPlatforms.All;

		// Assert
		Assert.Equal(["linux", "frr", "nokia-srl", "vyos", "mikrotik"], platforms.Select(static platform => platform.Name));
		Assert.Equal(["linux", "frr", "nokia_srl", "vyos", "mikrotik_routeros"], platforms.Select(static platform => platform.DeviceType));
		Assert.Equal(["hostname", "uname", "echo live-tier", "ip address show lo"], platforms[0].Commands.Select(static step => step.Command));
		Assert.Equal([null, null, null, "linux_ip_address_show"], platforms[0].Commands.Select(static step => step.Template));
		Assert.Equal(["show running-config", "show ip forwarding"], platforms[1].Commands.Select(static step => step.Command));
		Assert.Equal(["info from state / system name", "info from running / system logging"], platforms[2].Commands.Select(static step => step.Command));
		Assert.Equal(["show host name", "show configuration commands | match offload", "show configuration commands | match syslog"], platforms[3].Commands.Select(static step => step.Command));
		Assert.Equal(["/system identity print", "/system license print"], platforms[4].Commands.Select(static step => step.Command));
		Assert.Equal(["mikrotik_routeros_system_identity_print", null], platforms[4].Commands.Select(static step => step.Template));
		Assert.Equal("hostname", platforms[0].HostNameCommand);
		Assert.Equal([null, null, null, null], platforms.Skip(1).Select(static platform => platform.HostNameCommand));
		Assert.Equal(["NokiaSrl1!"], platforms[2].Secrets);
		Assert.Equal(["admin"], platforms[3].Secrets);
	}

	/// <summary>Verifies that a platform is found by its name, and that a name that no platform has is refused.</summary>
	[Fact]
	public void Named_AKnownAndAnUnknownName_FindsThePlatformAndRefusesTheOther()
	{
		// Act
		RecordedPlatform found = RecordedPlatforms.Named("vyos");
		ArgumentException refused = Assert.Throws<ArgumentException>(() => RecordedPlatforms.Named("arista"));

		// Assert
		Assert.Equal("vyos", found.DeviceType);
		Assert.Contains("arista", refused.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that the fixture folder holds only the transcript and the results of the recorded platforms, and that each platform has both or neither.</summary>
	[Fact]
	public void Folder_HoldsTheTwoFilesOfEachPlatformAndNothingElse()
	{
		// Arrange
		IReadOnlyList<string> names = RecordedFixtures.FileNames();
		string[] known = [.. RecordedPlatforms.All.SelectMany(static platform => (IEnumerable<string>)[platform.Name + RecordedFixtures.SESSION_SUFFIX, platform.Name + RecordedFixtures.RESULTS_SUFFIX])];

		// Act
		string[] unknown = [.. names.Except(known, StringComparer.Ordinal)];
		string[] unpaired = [.. RecordedPlatforms.All.Where(platform => names.Contains(platform.Name + RecordedFixtures.SESSION_SUFFIX, StringComparer.Ordinal) != names.Contains(platform.Name + RecordedFixtures.RESULTS_SUFFIX, StringComparer.Ordinal)).Select(static platform => platform.Name)];

		// Assert
		Assert.Empty(unknown);
		Assert.Empty(unpaired);
	}

	/// <summary>Gets the names of the recorded platforms.</summary>
	/// <returns>One row for each platform.</returns>
	public static TheoryData<string> Platforms() => [.. RecordedPlatforms.All.Select(static platform => platform.Name)];

	/// <summary>
	/// Verifies that a platform is marked committed exactly when both of its fixture files are in the folder: files with the platform not marked fail with the instruction to mark it in the commit of the fixtures, and a platform marked committed whose files are missing fails, so a
	/// later deletion cannot send a platform back to skipping.
	/// </summary>
	/// <param name="name">The name of the platform.</param>
	[Theory]
	[MemberData(nameof(Platforms))]
	public void Committed_OfAPlatform_IsTrueExactlyWhenBothFixtureFilesExist(string name)
	{
		// Arrange
		RecordedPlatform platform = RecordedPlatforms.Named(name);
		bool filesExist = File.Exists(RecordedFixtures.SessionPath(platform)) && File.Exists(RecordedFixtures.ResultsPath(platform));

		// Assert
		Assert.True(
			filesExist == platform.Committed,
			filesExist
				? $"The fixture files of {platform.Name} are committed: set Committed in the fixture commit."
				: $"{platform.Name} is marked committed and its fixture files are missing.");
	}

	/// <summary>Verifies the four states of a folder: no file skips with the reason for a platform that is not marked committed, a lone transcript and a lone results file are incomplete fixtures that fail, and both files return.</summary>
	[Fact]
	public void RequireOrSkip_TheFourStatesOfAFolder_SkipFailFailReturn()
	{
		// Arrange
		RecordedPlatform platform = new("scratch", "linux", [new("uname")]);
		string folder = Directory.CreateTempSubdirectory("nettiller-catalog-test-").FullName;
		try
		{
			// Act
			Exception? none = Outcome(platform, folder);
			File.WriteAllText(RecordedFixtures.SessionPath(platform, folder), "x");
			Exception? loneSession = Outcome(platform, folder);
			File.Delete(RecordedFixtures.SessionPath(platform, folder));
			File.WriteAllText(RecordedFixtures.ResultsPath(platform, folder), "x");
			Exception? loneResults = Outcome(platform, folder);
			File.WriteAllText(RecordedFixtures.SessionPath(platform, folder), "x");
			Exception? both = Outcome(platform, folder);

			// Assert
			Assert.Contains("No fixture has been recorded for scratch yet", Assert.IsType<Xunit.Sdk.SkipException>(none).Message, StringComparison.Ordinal);
			Assert.Contains("The fixture of scratch is incomplete", Assert.IsType<Xunit.Sdk.FailException>(loneSession).Message, StringComparison.Ordinal);
			Assert.Contains("The fixture of scratch is incomplete", Assert.IsType<Xunit.Sdk.FailException>(loneResults).Message, StringComparison.Ordinal);
			Assert.Null(both);
		}
		finally
		{
			Directory.Delete(folder, recursive: true);
		}
	}

	/// <summary>Verifies that a platform that is marked committed fails when its files are missing from the folder, and that the message names the folder.</summary>
	[Fact]
	public void RequireOrSkip_ACommittedPlatformWithoutFiles_FailsAndNamesTheFolder()
	{
		// Arrange
		RecordedPlatform committed = new("scratch", "linux", [new("uname")], Committed: true);
		string folder = Directory.CreateTempSubdirectory("nettiller-catalog-test-").FullName;
		try
		{
			// Act
			Exception? outcome = Outcome(committed, folder);

			// Assert
			Exception failure = Assert.IsType<Xunit.Sdk.FailException>(outcome);
			Assert.Contains("The fixture of scratch is marked committed", failure.Message, StringComparison.Ordinal);
			Assert.Contains(folder, failure.Message, StringComparison.Ordinal);
			Assert.DoesNotContain("No fixture has been recorded", failure.Message, StringComparison.Ordinal);
		}
		finally
		{
			Directory.Delete(folder, recursive: true);
		}
	}

	/// <summary>Returns what the requirement of a platform did: the exception of a skip or of a failure, or <see langword="null"/>. <c>Record.Exception</c> lets a skip through, which would end the calling test as skipped.</summary>
	private static Exception? Outcome(RecordedPlatform platform, string folder)
	{
		try
		{
			RecordedFixtures.RequireOrSkip(platform, folder);
			return null;
		}
		catch (Xunit.Sdk.SkipException exception)
		{
			return exception;
		}
		catch (Xunit.Sdk.FailException exception)
		{
			return exception;
		}
	}
}
