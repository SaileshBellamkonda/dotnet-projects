// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Governance.AuditChain.ChainFixtures;

namespace GoldBull.NetTiller.Governance.AuditChain;

public sealed partial class AuditChainVerifierTests
{
	/// <summary>
	/// Verifies that a line that is not a record of the chain fails at its place with the malformed reason, whatever way it is wrong: not JSON, a member missing, extra, twice or in another place, a value of another type or form, text after the object, a comment
	/// and a line over the limit; nothing that is not hashed can ride along on a record that verifies.
	/// </summary>
	/// <param name="name">What is wrong with the record.</param>
	/// <param name="change">The change that makes the second record of a chain of three that.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(NotRecords))]
	public async Task Verify_WhenALineIsNotARecord_FailsAtItWithTheMalformedReason(string name, Func<string, string> change)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(change);
		string[] chain = await ChainOfAsync(FiveEvents()[..3]);
		string[] tampered = [chain[0], change(chain[1]), chain[2]];
		Assert.True(!string.IsNullOrEmpty(name) && tampered[1] != chain[1], $"The change '{name}' left the record as it was.");

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(tampered);

		// Assert
		AssertFailure(result, 1, AuditChainFailure.Malformed, MALFORMED, chain);
	}

	/// <summary>
	/// Verifies that a record that is missing from the sequence (a null element) fails at its place with the malformed reason.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_WhenARecordIsNull_FailsAtItWithTheMalformedReason()
	{
		// Arrange
		string[] chain = await FiveAsync();
		string?[] tampered = [chain[0], null, chain[2]];

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(tampered!);

		// Assert
		AssertFailure(result, 1, AuditChainFailure.Malformed, MALFORMED, chain);
	}

	/// <summary>
	/// Verifies that a text with a lone surrogate written as an escape is not a record: the reader refuses the escape, so the line fails at its place as malformed, and no text that is not valid Unicode ever reaches the hash.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_WhenATextHoldsALoneSurrogate_FailsAtItsPlace()
	{
		// Arrange
		string[] chain = await FiveAsync();
		string[] tampered = [chain[0], chain[1].Replace("bravo.example.net", "bravo\\ud800.example.net", StringComparison.Ordinal), chain[2]];

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(tampered);

		// Assert
		AssertFailure(result, 1, AuditChainFailure.Malformed, MALFORMED, chain);
	}

	/// <summary>
	/// Verifies that no message quotes the content of a record: the content of the record that was edited (a host name that stands for secret text) is in no part of the result, and every message is the fixed text of its reason.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_WhenARecordIsEdited_QuotesNothingOfItsContent()
	{
		// Arrange
		string[] chain = await ChainOfAsync(Baseline with { Host = "canary-4711.example.net" }, Baseline with { Host = "canary-4712.example.net" });
		string[] tampered = [chain[0], chain[1].Replace("canary-4712", "canary-9999", StringComparison.Ordinal)];

		// Act
		AuditChainVerification result = AuditChainVerifier.Verify(tampered);

		// Assert
		Assert.Equal(HASH, result.Message);
		Assert.DoesNotContain("canary", result.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("canary", result.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a record whose text holds a letter outside ASCII, a character outside the first plane, quotes, a backslash and a control character verifies, from a sequence and from a stream, with the hash of the independent implementation: the escapes of the line and the
	/// text that is hashed agree.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_OfARecordWithNonAsciiAndEscapedText_Verifies()
	{
		// Arrange
		string[] chain = await ChainOfAsync(Baseline with { Host = "caf\u00e9 \"q\" \\ \U0001F600\t.example.net" });
		using MemoryStream stream = new(Encoding.UTF8.GetBytes(chain[0] + "\n"));

		// Act
		AuditChainVerification fromSequence = AuditChainVerifier.Verify(chain);
		AuditChainVerification fromStream = await AuditChainVerifier.VerifyAsync(stream, Ct);

		// Assert
		Assert.True(fromSequence.IsValid);
		Assert.Equal("42919adc85a24531a28febb92c1f124ee12d10c04d7082513a0153648d23ef61", fromSequence.Head.Hash);
		Assert.Equal(fromSequence.Head, fromStream.Head);
	}

	/// <summary>
	/// Verifies that the verifier refuses a missing sequence and a missing stream.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Verify_WithoutRecords_Throws()
	{
		// Arrange
		IEnumerable<string>? records = null;
		Stream? stream = null;

		// Act
		ArgumentNullException fromSequence = Assert.Throws<ArgumentNullException>(() => AuditChainVerifier.Verify(records!));
		ArgumentNullException fromStream = await Assert.ThrowsAsync<ArgumentNullException>(() => AuditChainVerifier.VerifyAsync(stream!, Ct));

		// Assert
		Assert.Equal("records", fromSequence.ParamName);
		Assert.Equal("records", fromStream.ParamName);
	}
}
