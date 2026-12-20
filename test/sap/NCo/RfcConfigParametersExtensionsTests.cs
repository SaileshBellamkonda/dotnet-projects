// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo;

/// <summary>
/// Tests of <see cref="RfcConfigParametersExtensions"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RfcConfigParametersExtensionsTests
{
	/// <summary>
	/// Verifies that a <c>B64:</c> password is decoded, and that a value that is not Base64 is kept.
	/// </summary>
	/// <param name="configured">The configured password.</param>
	/// <param name="expected">The password that NCo gets.</param>
	[Theory]
	[InlineData("B64:c2VjcmV0", "secret")]
	[InlineData("b64:c2VjcmV0", "secret")]
	[InlineData("B64:not base64", "B64:not base64")]
	[InlineData("plain", "plain")]
	public void ToRfcConfigParameters_ReadsThePassword(string configured, string expected)
	{
		Dictionary<string, string> config = new() { [RfcConfigParameters.Password] = configured };

		RfcConfigParameters parameters = config.ToRfcConfigParameters();

		Assert.Equal(expected, parameters[RfcConfigParameters.Password]);
	}

	/// <summary>
	/// Verifies that only passwords are decoded and that a parameter without a value is left out.
	/// </summary>
	[Fact]
	public void ToRfcConfigParameters_DecodesPasswordsOnlyAndSkipsNullValues()
	{
		Dictionary<string, string> config = new()
		{
			[RfcConfigParameters.User] = "B64:c2VjcmV0",
			[RfcConfigParameters.Client] = null!,
		};

		RfcConfigParameters parameters = config.ToRfcConfigParameters();

		Assert.Equal("B64:c2VjcmV0", parameters[RfcConfigParameters.User]);
		Assert.False(parameters.ContainsKey(RfcConfigParameters.Client));
	}
}
