// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Unit tests for <see cref="ConfigSnapshot"/>: it must never print its configuration text.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigSnapshotTests
{
	private static ConfigSnapshot Snapshot(string text) => new()
	{
		Text = text,
		Sha256 = ConfigHash.ComputeNormalized(text, "cisco_ios", HostNormalizer.Instance),
		Source = ConfigSource.Running,
		IsRedacted = false,
		DeviceType = "cisco_ios",
	};

	#region ToString

	/// <summary>
	/// Verifies that <see cref="ConfigSnapshot.ToString"/> describes the snapshot without printing any of its text (an unredacted snapshot must not leak through a log line), and that it reports the length instead.
	/// </summary>
	[Fact]
	public void ToString_DoesNotContainTheText()
	{
		// Arrange
		ConfigSnapshot snapshot = Snapshot("hostname router\nenable secret 5 $1$abcd$hashvalue\nusername admin password hunter2\nend");

		// Act
		string text = snapshot.ToString();
		string interpolated = $"{snapshot}";

		// Assert
		Assert.DoesNotContain("hunter2", text, StringComparison.Ordinal);
		Assert.DoesNotContain("hashvalue", text, StringComparison.Ordinal);
		Assert.DoesNotContain("hostname router", text, StringComparison.Ordinal);
		Assert.Equal(text, interpolated);
		Assert.Contains("cisco_ios", text, StringComparison.Ordinal);
		Assert.Contains(snapshot.Sha256, text, StringComparison.Ordinal);
		Assert.Contains("Length = " + snapshot.Text.Length.ToString(CultureInfo.InvariantCulture), text, StringComparison.Ordinal);
		Assert.Contains("IsRedacted = False", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a snapshot in a collection or an exception message is also safe, because the record's generated printing is replaced.
	/// </summary>
	[Fact]
	public void ToString_OfACollectionOfSnapshots_DoesNotContainTheText()
	{
		// Arrange
		List<ConfigSnapshot> snapshots = [Snapshot("password hunter2")];

		// Act
		string text = string.Join(';', snapshots);

		// Assert
		Assert.DoesNotContain("hunter2", text, StringComparison.Ordinal);
	}

	#endregion

	#region Equality

	/// <summary>
	/// Verifies that snapshots with the same members are equal, so callers can compare them.
	/// </summary>
	[Fact]
	public void Equals_SameMembers_AreEqual()
	{
		// Act & Assert
		Assert.Equal(Snapshot("hostname a"), Snapshot("hostname a"));
		Assert.NotEqual(Snapshot("hostname a"), Snapshot("hostname b"));
	}

	#endregion
}
