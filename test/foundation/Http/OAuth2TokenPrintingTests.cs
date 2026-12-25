// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Http;

/// <summary>
/// A record prints every property by default, which would put a token into any log that prints the record.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OAuth2TokenPrintingTests
{
	private static readonly DateTimeOffset _expiresAt = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

	[Fact]
	public void ATokenState_PrintsNoTokenAndNoHash()
	{
		OAuth2TokenState state = new()
		{
			AccessToken = "the-access-token",
			TokenType = "Bearer",
			ExpiresAt = _expiresAt,
			RefreshToken = "the-refresh-token",
			ConfiguredRefreshTokenHash = "the-configured-hash",
		};

		string printed = state.ToString();

		Assert.Contains("Bearer", printed, StringComparison.Ordinal);
		Assert.DoesNotContain("the-access-token", printed, StringComparison.Ordinal);
		Assert.DoesNotContain("the-refresh-token", printed, StringComparison.Ordinal);
		Assert.DoesNotContain("the-configured-hash", printed, StringComparison.Ordinal);
	}

	[Fact]
	public void AnAccessToken_PrintsNoToken()
	{
		OAuth2AccessToken token = new() { Value = "the-access-token", TokenType = "Bearer", ExpiresAt = _expiresAt };

		string printed = token.ToString();

		Assert.Contains("Bearer", printed, StringComparison.Ordinal);
		Assert.DoesNotContain("the-access-token", printed, StringComparison.Ordinal);
	}
}
