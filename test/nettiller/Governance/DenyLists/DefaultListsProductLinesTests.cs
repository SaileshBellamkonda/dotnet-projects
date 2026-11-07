// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Profiles.Port;

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// The check that a list of dangerous commands never denies what the product itself sends to the platform: the lines of the port-state profile of the platform (the status read, the diagnostics, the shutdown and the no-shutdown lines), the lines the
/// driver writes to set a session up and to leave it (paging, enable, entering and leaving configuration mode, the logout), and its save and commit commands. A session write gate turns an entry that collides with such a line into a feature of the product
/// that no longer works, so the lines are read from the descriptors and the profiles that the registry holds, and not typed in here: a line that a later change adds, or a platform that moves, is checked as it arrives.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DefaultListsProductLinesTests
{
	private const string INTERFACE_NAME = "ethernet1/1";

	/// <summary>
	/// Verifies that no entry of any list of the library denies a line that the product sends to its platform, and names the platform and the line when one does.
	/// </summary>
	[Fact]
	public void NoEntryOfAnyDefaultList_DeniesALineTheProductSendsToItsPlatform()
	{
		// Act
		string[] collisions =
		[
			.. DefaultLists.All.SelectMany(static entry => ProductLines(entry.Key).Where(line => entry.Value.Denies(line)).Select(line => $"{entry.Key}: a command of the list denies the line '{line}' that the product sends")),
		];

		// Assert
		Assert.Empty(collisions);
	}

	/// <summary>
	/// Verifies that the check is not empty: every platform that has a list yields lines (at least the status read of its profile or the commands of its descriptor), and a list made of the lines of a platform denies each of them, so that a collision
	/// of a real entry would be seen.
	/// </summary>
	[Fact]
	public void TheLinesTheProductSends_AreFoundForEveryPlatformWithAListAndAreDeniedByAListThatHoldsThem()
	{
		// Act
		string[] withoutLines = [.. DefaultLists.All.Select(static entry => entry.Key).Where(static key => ProductLines(key).Count == 0)];
		string[] notDenied = [.. DefaultLists.All.Select(static entry => entry.Key).Where(static key => !AllDenied(ProductLines(key)))];

		// Assert
		Assert.Empty(withoutLines);
		Assert.Empty(notDenied);
		Assert.DoesNotContain(DefaultLists.All.SelectMany(static entry => ProductLines(entry.Key)), static line => line.Contains(PortStateProfile.INTERFACE_PLACEHOLDER, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the profiles are found through the reader of the profiles for every platform that has a list, so that the shutdown and no-shutdown lines are part of the check of each of them.
	/// </summary>
	[Fact]
	public void TheProfiles_AreReadForEveryPlatformThatHasAList()
	{
		// Act
		string[] withAProfile = [.. DefaultLists.All.Select(static entry => entry.Key).Where(static key => AllDrivers.Registry.GetPortStateProfile(key) is not null)];

		// Assert
		Assert.Equal([.. DefaultLists.All.Select(static entry => entry.Key)], withAProfile);
		Assert.All(withAProfile, static key => Assert.NotEmpty(ProfileLines(key)));
	}

	private static bool AllDenied(IReadOnlyList<string> lines)
	{
		DangerousCommandList list = new() { Commands = [.. lines] };
		return lines.All(list.Denies);
	}

	private static IReadOnlyList<string> ProfileLines(string deviceType)
	{
		if (AllDrivers.Registry.GetPortStateProfile(deviceType) is not { } resolved)
		{
			return [];
		}

		PortStateProfile profile = resolved.Profile;
		List<string> lines = [profile.StatusCommand, .. profile.DiagnosticCommands, .. profile.ShutdownCommands, .. profile.NoShutdownCommands];
		return [.. lines.Select(static line => line.Replace(PortStateProfile.INTERFACE_PLACEHOLDER, INTERFACE_NAME, StringComparison.Ordinal))];
	}

	// Every line of text that the product sends to the platform by itself: the lines of the profile, and the commands of the descriptor that a session, a configuration send, a commit or a save write.
	private static IReadOnlyList<string> ProductLines(string deviceType)
	{
		Assert.True(AllDrivers.Registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform));
		List<string?> lines = [.. ProfileLines(deviceType)];
		lines.AddRange(platform.Setup.Select(static step => step.Command));
		lines.AddRange([platform.Enable?.Command, platform.Enable?.ExitCommand]);
		lines.AddRange([platform.Config?.EnterCommand, platform.Config?.ExitCommand, platform.Config?.ExitRefusalCommand]);
		lines.AddRange([platform.Commit.Command, platform.Commit.CheckCommand, platform.Commit.DiscardCommand, platform.Commit.CandidateDiffCommand, platform.Commit.CommentTemplate, platform.Commit.ConfirmedTemplate]);
		lines.Add(platform.Save?.Command);
		lines.AddRange([platform.Retrieval.RunningCommand, platform.Retrieval.StartupCommand]);
		lines.Add(platform.Terminal.LogoutCommand);
		return [.. lines.Where(static line => !string.IsNullOrWhiteSpace(line)).Select(static line => line!)];
	}
}
