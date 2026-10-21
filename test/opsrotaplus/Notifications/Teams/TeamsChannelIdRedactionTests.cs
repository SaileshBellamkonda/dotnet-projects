// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves <see cref="RedactorProvider"/> (Identifier) never writes a Teams channel identifier to logs in the clear.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class TeamsChannelIdRedactionTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Redact_WithALongId_KeepsOnlyAQuarterOfItVisible()
	{
		string? masked = RedactorProvider.Default.Redact(Taxonomy.Identifier, "oncall-alerts");
		Assert.Equal("**********rts", masked);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Redact_WithAnIdOfFewerThanFourCharacters_MasksEverything()
	{
		string? masked = RedactorProvider.Default.Redact(Taxonomy.Identifier, "ops");
		Assert.Equal("***", masked);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Redact_WithNull_ReturnsNull()
	{
		Assert.Null(RedactorProvider.Default.Redact(Taxonomy.Identifier, null));
	}
}
