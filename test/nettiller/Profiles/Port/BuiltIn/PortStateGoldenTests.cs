// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Profiles.Port.BuiltIn;

/// <summary>
/// Compares what the reader answers for the built-in platforms with the frozen vectors in <c>PortStateGolden.txt</c>: for each of the 20 device type keys that have a profile the rendered commands, the text of
/// every pattern list, the name pattern and the flags (the two derived ones included), and for the keys that must have none, that they have none.
/// </summary>
/// <remarks>
/// The file was written from the descriptors of the core while the profile was still a part of them, so the answer of the reader after the move is held to the same bytes. It is what keeps the 14 built-in
/// profiles pinned: a change to a profile fails here until the golden is changed with it on purpose.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortStateGoldenTests
{
	/// <summary>Gets the 20 device type keys that have a profile.</summary>
	/// <value>The keys.</value>
	public static TheoryData<string> ProfileKeys => [.. PortStateGolden.ProfileKeys];

	/// <summary>Gets the device type keys that must have no profile.</summary>
	/// <value>The keys.</value>
	public static TheoryData<string> KeysWithoutProfile => [.. PortStateGolden.KeysWithoutProfile];

	/// <summary>
	/// Verifies the shape of the golden itself, so that the comparisons below are not vacuous: it holds a block for each of the 20 keys that have a profile and a line for each key that must have none, nothing
	/// else, 15 distinct profiles, and for every profile the five interface names with a status command that leads the diagnostics.
	/// </summary>
	[Fact]
	public void Golden_HoldsTwentyProfileKeysTheKeysWithoutOneAndFifteenDistinctProfiles()
	{
		// Arrange
		IReadOnlyDictionary<string, IReadOnlyList<string>> blocks = PortStateGolden.Blocks;
		string[] expectedHeaders =
		[
			.. PortStateGolden.ProfileKeys.Select(PortStateGolden.ProfileHeader),
			.. PortStateGolden.KeysWithoutProfile.Select(PortStateGolden.NoProfileLine),
		];

		// Act
		string[] headers = [.. blocks.Keys];
		string[] bodies = [.. PortStateGolden.ProfileKeys.Where(key => blocks.ContainsKey(PortStateGolden.ProfileHeader(key))).Select(key => string.Join('\n', blocks[PortStateGolden.ProfileHeader(key)].Skip(1))).Distinct(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(20, PortStateGolden.ProfileKeys.Distinct(StringComparer.Ordinal).Count());
		Assert.Equal(expectedHeaders, headers);
		Assert.Equal(15, bodies.Length);
		foreach (string key in PortStateGolden.ProfileKeys)
		{
			string[] block = [.. blocks[PortStateGolden.ProfileHeader(key)]];
			Assert.Equal(PortStateGolden.InterfaceNames, [.. block.Where(static line => line.StartsWith("\tinterface\t", StringComparison.Ordinal)).Select(ValueOf)]);

			// The flag is part of every block, and only the RouterOS block says that an empty reply is a missing interface.
			string flag = ValueOf(Assert.Single(block, static line => line.StartsWith("\tempty-reply-is-not-found\t", StringComparison.Ordinal)));
			Assert.Equal(string.Equals(key, "mikrotik_routeros", StringComparison.Ordinal) ? "true" : "false", flag);
			foreach (string name in PortStateGolden.InterfaceNames)
			{
				int at = Array.IndexOf(block, "\tinterface\t" + name);
				Assert.StartsWith("\t\tstatus\t", block[at + 1], StringComparison.Ordinal);
				Assert.StartsWith("\t\tdiagnostic\t", block[at + 2], StringComparison.Ordinal);
				Assert.Equal(ValueOf(block[at + 1]), ValueOf(block[at + 2]));
			}
		}
	}

	/// <summary>
	/// Verifies, for each of the 20 keys, that the profile the reader answers on the default registry renders to the block of the golden: the same flags, name pattern, excluded device types, pattern texts and, for
	/// each interface name, the same commands in the same order.
	/// </summary>
	/// <param name="key">The device type key.</param>
	[Theory]
	[MemberData(nameof(ProfileKeys))]
	public void Reader_OfAProfileKey_EqualsTheGolden(string key)
	{
		// Arrange
		Assert.True(PortStateGolden.Blocks.TryGetValue(PortStateGolden.ProfileHeader(key), out IReadOnlyList<string>? golden), $"The golden holds no block for the key '{key}'.");
		ResolvedPortStateProfile? resolved = AllDrivers.Registry.GetPortStateProfile(key);

		// Act
		Assert.NotNull(resolved);
		IReadOnlyList<string> current = PortStateGolden.RenderProfile(key, resolved);

		// Assert
		Assert.Equal(golden, current);
	}

	/// <summary>
	/// Verifies that a key the golden names as having no profile has none, although the registry knows the key.
	/// </summary>
	/// <param name="key">The device type key.</param>
	[Theory]
	[MemberData(nameof(KeysWithoutProfile))]
	public void Reader_OfAKeyWithoutAProfile_AnswersNull(string key)
	{
		// Arrange
		Assert.Contains(PortStateGolden.NoProfileLine(key), PortStateGolden.Blocks.Keys);

		// Act
		bool found = AllDrivers.Registry.TryGetPlatform(key, out PlatformDescriptor? platform);

		// Assert
		Assert.True(found);
		Assert.NotNull(platform);
		Assert.Null(AllDrivers.Registry.GetPortStateProfile(key));
	}

	/// <summary>
	/// Verifies that the keys of the golden together are exactly the device types of the default registry, so that a platform that is added or moved out of the registry has to be
	/// frozen here, or removed here, too; and that a key answers a profile exactly when the golden says it has one.
	/// </summary>
	[Fact]
	public void Golden_NamesExactlyTheDeviceTypesOfTheDefaultRegistry()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;
		string[] named = [.. PortStateGolden.ProfileKeys.Concat(PortStateGolden.KeysWithoutProfile).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

		// Act
		string[] registered = [.. registry.DeviceTypes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(registered, named);
		Assert.All(registry.DeviceTypes, key => Assert.Equal(PortStateGolden.ProfileKeys.Contains(key), registry.GetPortStateProfile(key) is not null));
	}

	/// <summary>
	/// Rewrites <c>PortStateGolden.txt</c> from what the reader answers on the default registry. It does nothing unless the environment variable <c>NETTILLER_UPDATE_PORT_GOLDEN</c> is set to <c>1</c>, so a normal
	/// run never changes the file; rebuild the project after a rewrite, because the file is embedded.
	/// </summary>
	[Fact]
	public void Regenerate_WithTheOptInSet_RewritesTheGoldenFromTheReader()
	{
		// Arrange
		Assert.SkipUnless(
			string.Equals(Environment.GetEnvironmentVariable(PortStateGolden.UPDATE_VARIABLE), "1", StringComparison.Ordinal),
			$"Set {PortStateGolden.UPDATE_VARIABLE}=1 to rewrite PortStateGolden.txt from the profiles the reader answers.");

		// Act
		PortStateGolden.Write(AllDrivers.Registry);

		// Assert
		Assert.Contains("profile\tcisco_ios", PortStateGolden.RenderFile(AllDrivers.Registry), StringComparison.Ordinal);
	}

	// The value of a line of the golden: what follows its indentation and its kind.
	private static string ValueOf(string line) => line.TrimStart('\t').Split('\t', 2)[1];
}
