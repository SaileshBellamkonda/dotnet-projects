// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests that the output a read timeout carries is scrubbed before it is cut to its last part, so a secret that the cut would split does not survive as a fragment.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionContextTailTests
{
	// The most characters of output that an exception carries.
	private const int CAP = 8192;

	private readonly ManualTimeProvider _time = new();

	private SessionContext NewContext(ScriptedDeviceTransport transport) =>
		new(transport, TestSessions.Options("cisco_ios", _time), VendorDescriptors.CiscoIos(), new SecretSet(TestSessions.PASSWORD, TestSessions.SECRET), new PatternCache());

	// Output that ends CAP characters after the cut and holds a secret that the cut splits: "offset" characters of the secret lie in front of the cut.
	private static string OutputSplitting(string secret, int offset, char filler)
	{
		int start = 10_000;
		int cut = start + offset;
		int end = cut + CAP;
		return new string(filler, start) + secret + new string(filler, end - (start + secret.Length));
	}

	/// <summary>
	/// Verifies that a password that the cut splits is not left as its tail: the end of the output holds the mask, or nothing, in its place.
	/// </summary>
	/// <param name="offset">How many characters of the password lie in front of the cut.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(4)]
	[InlineData(7)]
	[InlineData(11)]
	public async Task TimeoutOf_WhenThePasswordIsSplitByTheCut_DoesNotKeepItsEnd(int offset)
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		SessionContext context = NewContext(transport);
		string flood = OutputSplitting(TestSessions.PASSWORD, offset, 'a');
		string fragment = TestSessions.PASSWORD[offset..];

		// Act
		DeviceReadTimeoutException error = context.TimeoutOf(flood, TimeSpan.FromSeconds(4));

		// Assert
		Assert.DoesNotContain(fragment, error.PartialOutput, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD, error.PartialOutput, StringComparison.Ordinal);
		Assert.True(error.PartialOutput!.Length <= CAP + SecretSet.MASK.Length);
	}

	/// <summary>
	/// Verifies that a short secret, which is masked only when it stands alone, is not left as its end when the cut splits it.
	/// </summary>
	[Fact]
	public async Task TimeoutOf_WhenThePrivilegedModeSecretIsSplitByTheCut_DoesNotKeepItsEnd()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		SessionContext context = NewContext(transport);
		string flood = new string('a', 10_000) + " " + TestSessions.SECRET + " " + new string('b', CAP - 5);

		// Act
		DeviceReadTimeoutException error = context.TimeoutOf(flood, TimeSpan.FromSeconds(4));

		// Assert
		Assert.DoesNotContain("cret", error.PartialOutput, StringComparison.Ordinal);
		Assert.True(error.PartialOutput!.Length <= CAP + SecretSet.MASK.Length);
	}

	/// <summary>
	/// Verifies that a secret in the part that is kept is masked whole, and that the end of the output is what is kept.
	/// </summary>
	[Fact]
	public async Task TimeoutOf_WhenTheSecretIsInsideTheKeptPart_MasksItAndKeepsTheEnd()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		SessionContext context = NewContext(transport);
		string flood = new string('a', 20_000) + " " + TestSessions.PASSWORD + " end";

		// Act
		DeviceReadTimeoutException error = context.TimeoutOf(flood, TimeSpan.FromSeconds(4));

		// Assert
		Assert.EndsWith(SecretSet.MASK + " end", error.PartialOutput, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD, error.PartialOutput, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the end of a secret that began in front of the part that is scrubbed is dropped even when masks make the scrubbed part short: the part that is kept never starts with the end of a secret.
	/// </summary>
	[Fact]
	public async Task TimeoutOf_WhenMasksShrinkTheScrubbedPart_DoesNotKeepTheEndOfASecretFromInFrontOfIt()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		SessionContext context = NewContext(transport);
		int reach = TestSessions.PASSWORD.Length;
		int cut = 10_019;
		int windowStart = cut - reach;
		string password = TestSessions.PASSWORD;
		string flood = new string('a', windowStart - 5)
			+ password
			+ new string('a', cut - (windowStart - 5 + password.Length))
			+ new string('b', 1000) + password + new string('b', 1000) + password
			+ new string('b', CAP - 2000 - (2 * password.Length));

		// Act
		DeviceReadTimeoutException error = context.TimeoutOf(flood, TimeSpan.FromSeconds(4));

		// Assert
		Assert.Equal(cut + CAP, flood.Length);
		Assert.DoesNotContain("4ssword", error.PartialOutput, StringComparison.Ordinal);
		Assert.Contains(SecretSet.MASK, error.PartialOutput, StringComparison.Ordinal);
		Assert.True(error.PartialOutput!.Length <= CAP + SecretSet.MASK.Length);
	}
}
