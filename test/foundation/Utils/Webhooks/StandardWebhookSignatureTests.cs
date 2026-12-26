// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Webhooks;

/// <summary>
/// Tests <see cref="StandardWebhookSignature"/>. The vector is the example that the Standard Webhooks reference libraries
/// publish (secret, identifier, timestamp, body and signature); the signed content is <c>{id}.{timestamp}.{body}</c> under
/// HMAC-SHA256 with the decoded secret, as the specification's section on symmetric signatures defines it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StandardWebhookSignatureTests
{
	private const string KEY = "MfKQ9r8GKYqrTwjUPD8ILPZIo2LaLaSw";
	private const string SECRET = "whsec_" + KEY;
	private const string ID = "msg_p5jXN8AQM9LWM0D4loKWxJek";
	private const long TIMESTAMP = 1_614_265_330;
	private const string TIMESTAMP_TEXT = "1614265330";
	private const string SIGNATURE = "v1,g0hM9SsE+OTPJTGt/tmIKtSyZlE3uFJELVlNIOLJ1OE=";

	private static ReadOnlySpan<byte> Body => """{"test": 2432232314}"""u8;

	/// <summary>Verifies the published vector, with and without the prefix of the secret.</summary>
	/// <param name="secret">The secret.</param>
	[Theory]
	[InlineData(SECRET)]
	[InlineData(KEY)]
	public void Sign_PublishedVector_GivesThePublishedSignature(string secret)
	{
		Assert.Equal(SIGNATURE, StandardWebhookSignature.Sign(secret, ID, TIMESTAMP, Body));
		Assert.True(StandardWebhookSignature.Verify(secret, ID, TIMESTAMP_TEXT, Body, SIGNATURE));
	}

	/// <summary>Verifies that one match among several signatures is enough, as a sender rotating its secret sends them.</summary>
	[Fact]
	public void Verify_SeveralSignatures_AcceptsTheOneThatMatches()
	{
		string header = $"v1a,AAAA v1,{Convert.ToBase64String(new byte[32])} {SIGNATURE}";

		Assert.True(StandardWebhookSignature.Verify(SECRET, ID, TIMESTAMP_TEXT, Body, header));
	}

	/// <summary>Verifies that no header without the right signature of this version passes.</summary>
	/// <param name="header">The signature header.</param>
	[Theory]
	[InlineData("")]
	[InlineData("v1,")]
	[InlineData("g0hM9SsE+OTPJTGt/tmIKtSyZlE3uFJELVlNIOLJ1OE=")]
	[InlineData("v2,g0hM9SsE+OTPJTGt/tmIKtSyZlE3uFJELVlNIOLJ1OE=")]
	[InlineData("v1,g0hM9SsE+OTPJTGt/tmIKtSyZlE3uFJELVlNIOLJ1OA=")]
	[InlineData("v1,g0hM9SsE+OTPJTGt/tmIKtSyZlE3uFJELVlNIOLJ")]
	[InlineData("v1,g0hM9SsE+OTPJTGt/tmIKtSyZlE3uFJELVlNIOLJ1OE=AAAA")]
	[InlineData("v1,not base64 at all")]
	[InlineData("v1a,g0hM9SsE+OTPJTGt/tmIKtSyZlE3uFJELVlNIOLJ1OE=")]
	public void Verify_NoMatchingSignature_IsRefused(string header)
	{
		Assert.False(StandardWebhookSignature.Verify(SECRET, ID, TIMESTAMP_TEXT, Body, header));
	}

	/// <summary>Verifies that the signature covers the identifier, the timestamp, the body and the secret.</summary>
	[Fact]
	public void Verify_AnythingChanged_IsRefused()
	{
		Assert.False(StandardWebhookSignature.Verify(SECRET, ID + "x", TIMESTAMP_TEXT, Body, SIGNATURE));
		Assert.False(StandardWebhookSignature.Verify(SECRET, ID, "1614265331", Body, SIGNATURE));
		Assert.False(StandardWebhookSignature.Verify(SECRET, ID, TIMESTAMP_TEXT, """{"test": 2432232315}"""u8, SIGNATURE));
		Assert.False(StandardWebhookSignature.Verify("whsec_" + Convert.ToBase64String(new byte[24]), ID, TIMESTAMP_TEXT, Body, SIGNATURE));
	}

	/// <summary>
	/// Verifies that the parts of the signed content cannot be shifted: the identifier holds no full stop and the timestamp
	/// is digits only, so one signature belongs to one split of the content.
	/// </summary>
	[Fact]
	public void Verify_PartsThatCouldBeShifted_AreRefused()
	{
		string signature = StandardWebhookSignature.Sign(SECRET, "msg", TIMESTAMP, "5.body"u8);

		Assert.False(StandardWebhookSignature.Verify(SECRET, $"msg.{TIMESTAMP_TEXT}", "5", "body"u8, signature));
		Assert.False(StandardWebhookSignature.Verify(SECRET, "msg", $"{TIMESTAMP_TEXT}.5", "body"u8, signature));
		Assert.Throws<ArgumentException>(() => StandardWebhookSignature.Sign(SECRET, "msg.1", TIMESTAMP, "body"u8));
	}

	/// <summary>Verifies that a timestamp header that is not a plain number is refused.</summary>
	/// <param name="timestamp">The timestamp header.</param>
	[Theory]
	[InlineData("")]
	[InlineData(" 1614265330")]
	[InlineData("+1614265330")]
	[InlineData("-1")]
	[InlineData("1e9")]
	[InlineData("now")]
	public void Verify_TimestampThatIsNoNumber_IsRefused(string timestamp)
	{
		Assert.False(StandardWebhookSignature.Verify(SECRET, ID, timestamp, Body, SIGNATURE));
	}

	/// <summary>Verifies that a secret that decodes to no key is a fault and never a key, since anyone can sign with it.</summary>
	/// <param name="secret">The secret.</param>
	[Theory]
	[InlineData("whsec_")]
	[InlineData("whsec_not base64!")]
	public void SignAndVerify_UnusableSecret_Throws(string secret)
	{
		Assert.Throws<FormatException>(() => StandardWebhookSignature.Sign(secret, ID, TIMESTAMP, "body"u8));
		Assert.Throws<FormatException>(() => StandardWebhookSignature.Verify(secret, ID, TIMESTAMP_TEXT, "body"u8, SIGNATURE));
	}

	/// <summary>Verifies the guards of the arguments.</summary>
	[Fact]
	public void SignAndVerify_MissingArgument_Throws()
	{
		Assert.Throws<ArgumentException>(() => StandardWebhookSignature.Sign(string.Empty, ID, TIMESTAMP, "body"u8));
		Assert.Throws<ArgumentException>(() => StandardWebhookSignature.Sign(SECRET, string.Empty, TIMESTAMP, "body"u8));
		Assert.Throws<ArgumentOutOfRangeException>(() => StandardWebhookSignature.Sign(SECRET, ID, -1, "body"u8));
		Assert.Throws<ArgumentNullException>(() => StandardWebhookSignature.Verify(SECRET, null!, TIMESTAMP_TEXT, "body"u8, SIGNATURE));
		Assert.Throws<ArgumentNullException>(() => StandardWebhookSignature.Verify(SECRET, ID, null!, "body"u8, SIGNATURE));
		Assert.Throws<ArgumentNullException>(() => StandardWebhookSignature.Verify(SECRET, ID, TIMESTAMP_TEXT, "body"u8, null!));
	}
}
