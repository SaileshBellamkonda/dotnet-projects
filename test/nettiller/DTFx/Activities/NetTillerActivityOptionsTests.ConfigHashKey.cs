// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Unit tests for the <see cref="NetTillerActivityOptions.ConfigHashKey"/> rule of <see cref="NetTillerActivityOptionsValidator"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerActivityOptionsConfigHashKeyTests
{
	private static readonly NetTillerActivityOptionsValidator _validator = new();

	/// <summary>
	/// Verifies that no key (the default) and a base64 key of at least the minimum length are accepted.
	/// </summary>
	/// <param name="key">The key text, or <see langword="null"/> for none.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("AQIDBAUGBwgJCgsMDQ4PEBESExQVFhcYGRobHB0eHyA=")]
	public void Validate_NoKeyOrAUsableKey_Succeeds(string? key)
	{
		// Arrange
		NetTillerActivityOptions options = new() { ConfigHashKey = key };

		// Act
		ValidateOptionsResult result = _validator.Validate(null, options);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Null(new NetTillerActivityOptions().ConfigHashKey);
	}

	/// <summary>
	/// Verifies that a key that is not base64 text, one that is empty or blank, and one that decodes to fewer bytes than the minimum fail validation, and that the message names the option and never
	/// repeats the key.
	/// </summary>
	/// <param name="key">The key text.</param>
	[Theory]
	[InlineData("this is not base64 !!")]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("c2hvcnQ=")]
	public void Validate_AKeyThatIsNotUsable_FailsWithoutQuotingIt(string key)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(key);
		NetTillerActivityOptions options = new() { ConfigHashKey = key };

		// Act
		ValidateOptionsResult result = _validator.Validate(null, options);

		// Assert
		Assert.True(result.Failed);
		string failures = string.Concat(result.Failures!);
		Assert.Contains(nameof(NetTillerActivityOptions.ConfigHashKey), failures, StringComparison.Ordinal);
		if (key.Trim().Length > 0)
		{
			Assert.DoesNotContain(key.Trim(), failures, StringComparison.Ordinal);
		}
	}
}
