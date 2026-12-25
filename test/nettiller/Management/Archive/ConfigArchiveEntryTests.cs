// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Tests of <see cref="ConfigArchiveEntry"/>: an entry that is logged by accident must not carry the configuration.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigArchiveEntryTests
{
	[Fact]
	public void ToString_OfAnEntry_DoesNotPrintTheText()
	{
		// Arrange
		ConfigArchiveEntry entry = new()
		{
			DeviceKey = "cmdb-100",
			Source = ConfigSource.Running,
			DeviceType = "cisco_ios",
			Text = "hostname edge-1",
			Sha256 = "1111111111111111111111111111111111111111111111111111111111111111",
			CapturedAt = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
		};

		// Act
		string description = new ConfigArchiveVersion { VersionId = "1", Entry = entry }.ToString();

		// Assert
		Assert.DoesNotContain("hostname", description, StringComparison.Ordinal);
		Assert.Contains("cmdb-100", description, StringComparison.Ordinal);
	}
}
