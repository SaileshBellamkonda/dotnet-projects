// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

namespace GoldBull.Ssh.Audit.Tests;

// A check of a part of a chain, started after a link the caller trusts.
public sealed partial class HashChainTests
{
	private static SshAuditChainHead LinkOf(SshAuditRecord record) => new() { Sequence = record.Event.Sequence, Digest = record.Chain.Digest };

	private static SshAuditChainPoint[] Points(IEnumerable<SshAuditRecord> records) =>
		[.. records.Select(static record => new SshAuditChainPoint(record.Event.Sequence, record.Chain.PreviousDigest, record.Chain.Digest))];

	[Fact]
	[Trait("Case", "TC-AUDIT-012")]
	public void LaterPart_HoldsWhenCheckedAfterTheLinkBeforeIt()
	{
		SshAuditChain chain = new();
		SshAuditRecord[] records = Chain(10, chain);
		SshAuditChainHead link = LinkOf(records[3]);
		SshAuditVerification whole = new() { Fault = SshAuditChainFault.None, LastIntactSequence = 10 };

		Assert.Equal(whole, SshAuditChainVerifier.Verify(records[4..], after: link));
		Assert.Equal(whole, SshAuditChainVerifier.Verify(records[4..], chain.Head, link));
		Assert.Equal(whole, SshAuditChainVerifier.VerifyLinks(Points(records[4..]), chain.Head, link));

		// Nothing after the link yet, and a head that names the link itself.
		Assert.Equal(new SshAuditVerification { Fault = SshAuditChainFault.None, LastIntactSequence = 4 }, SshAuditChainVerifier.Verify([], link, link));

		// Without the link the part is not a chain, as before.
		Assert.Equal(
			new SshAuditVerification { Fault = SshAuditChainFault.NotLinked, Position = 1, Sequence = 5, LastIntactSequence = 0 },
			SshAuditChainVerifier.Verify(records[4..]));
	}

	// An event before the link, one missing after it, or a link of another chain: each is said, none is passed over.
	[Theory]
	[Trait("Case", "TC-AUDIT-008")]
	[InlineData(3, 4, false, 4)]
	[InlineData(5, 4, false, 6)]
	[InlineData(4, 4, true, 5)]
	[InlineData(0, 4, false, 1)]
	public void PartThatDoesNotFollowTheLink_IsReportedAtItsFirstEvent(int from, int linked, bool otherDigest, long first)
	{
		SshAuditRecord[] records = Chain(10);
		SshAuditChainHead link = LinkOf(records[linked - 1]);

		if (otherDigest)
		{
			link = link with { Digest = records[0].Chain.Digest };
		}

		SshAuditVerification expected = new() { Fault = SshAuditChainFault.NotLinked, Position = 1, Sequence = first, LastIntactSequence = linked };

		Assert.Equal(expected, SshAuditChainVerifier.Verify(records[from..], after: link));
		Assert.Equal(expected, SshAuditChainVerifier.VerifyLinks(Points(records[from..]), after: link));
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-007")]
	public void ChangedEventInALaterPart_IsReported()
	{
		SshAuditRecord[] records = Chain(10);
		SshAuditChainHead link = LinkOf(records[3]);
		records[6] = records[6] with { Event = records[6].Event with { UserName = "mallory" } };

		Assert.Equal(
			new SshAuditVerification { Fault = SshAuditChainFault.Altered, Position = 3, Sequence = 7, LastIntactSequence = 6 },
			SshAuditChainVerifier.Verify(records[4..], after: link));
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-010")]
	public void LaterPart_IsStillHeldAgainstTheHead()
	{
		SshAuditChain chain = new();
		SshAuditRecord[] records = Chain(10, chain);
		SshAuditChainHead link = LinkOf(records[3]);
		SshAuditChain forger = new(link);
		SshAuditRecord[] rebuilt = [.. Enumerable.Range(50, 6).Select(number => forger.Append(Event(number)))];

		Assert.Equal(
			new SshAuditVerification { Fault = SshAuditChainFault.TailMissing, LastIntactSequence = 8 },
			SshAuditChainVerifier.Verify(records[4..8], chain.Head, link));
		Assert.Equal(
			new SshAuditVerification { Fault = SshAuditChainFault.TailMissing, LastIntactSequence = 4 },
			SshAuditChainVerifier.Verify([], chain.Head, link));
		Assert.Equal(
			new SshAuditVerification { Fault = SshAuditChainFault.NotLinked, Position = 6, Sequence = 10, LastIntactSequence = 4 },
			SshAuditChainVerifier.Verify(rebuilt, chain.Head, link));

		// A head that names the link has to have its digest, and one older than the link cannot be compared.
		Assert.Equal(
			new SshAuditVerification { Fault = SshAuditChainFault.NotLinked, Sequence = 4, LastIntactSequence = 4 },
			SshAuditChainVerifier.Verify(records[4..], link with { Digest = records[0].Chain.Digest }, link));
		Assert.Throws<ArgumentException>(() => SshAuditChainVerifier.Verify(records[4..], LinkOf(records[2]), link));
		Assert.Throws<ArgumentException>(() => SshAuditChainVerifier.VerifyLinks(Points(records[4..]), LinkOf(records[2]), link));
	}

	[Theory]
	[Trait("Case", "TC-AUDIT-008")]
	[InlineData(0, 32)]
	[InlineData(4, 31)]
	public void LinkThatNoChainCouldHaveGiven_IsRefused(long sequence, int length)
	{
		SshAuditChainHead link = new() { Sequence = sequence, Digest = new byte[length] };

		Assert.Throws<ArgumentException>(() => SshAuditChainVerifier.Verify([], after: link));
		Assert.Throws<ArgumentException>(() => SshAuditChainVerifier.VerifyLinks([], after: link));
	}
}
