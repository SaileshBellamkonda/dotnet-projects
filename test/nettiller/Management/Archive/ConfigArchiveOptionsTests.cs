// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Tests of the defaults of <see cref="ConfigArchiveOptions"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigArchiveOptionsTests
{
	// One entry holds at most 4 MiB of text unless the host says otherwise.
	[Fact]
	public void MaxTextChars_ByDefault_IsFourMebi()
	{
		// Act
		ConfigArchiveOptions options = new();

		// Assert
		Assert.Equal(4 * 1024 * 1024, options.MaxTextChars);
	}
}
