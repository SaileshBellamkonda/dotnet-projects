// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>What the network process sends is refused before the memory it asks for is spent.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CodecLimitTests
{
	private static byte[] Number(uint value)
	{
		byte[] bytes = new byte[sizeof(uint)];
		BinaryPrimitives.WriteUInt32BigEndian(bytes, value);

		return bytes;
	}

	private static byte[] Block(params byte[] value) => [.. Number((uint)value.Length), .. value];

	private static void AssertRefused(SshMonitorMessageType type, byte[] body) =>
		Assert.Throws<SshException>(() => MonitorSamples.Decode(MonitorSamples.Frame(type, body), SshMonitorSender.NetworkProcess));

	// What is made once for the process is made before anything is measured.
	private static void WarmUp() =>
		_ = Assert.Throws<SshException>(() => MonitorSamples.Decode(MonitorSamples.Frame(SshMonitorMessageType.KexMessage, [])));

	// A type without a meaning, and one only the monitor sends, are refused at the header.
	[Theory]
	[InlineData((byte)0)]
	[InlineData((byte)30)]
	[InlineData((byte)255)]
	[InlineData((byte)SshMonitorMessageType.KexDone)]
	[InlineData((byte)SshMonitorMessageType.Done)]
	[Trait("Case", "TC-MONITOR-006")]
	public void Type_UnknownOrOfTheOtherSide_IsRefused(byte type) => AssertRefused((SshMonitorMessageType)type, []);

	// The length is judged against the type before a byte of the body is read; the stream holds the header alone.
	[Theory]
	[InlineData(uint.MaxValue)]
	[InlineData(0x8000_0000u)]
	[InlineData((uint)SshMonitorMaximum.KEX + 100)]
	[Trait("Case", "TC-MONITOR-007")]
	public async Task Length_BeyondTheMaximumOfTheType_IsRefusedWithoutABuffer(uint length)
	{
		using MemoryStream channel = new(MonitorSamples.Frame(SshMonitorMessageType.KexMessage, [], length));
		WarmUp();
		long before = GC.GetAllocatedBytesForCurrentThread();

		_ = await Assert.ThrowsAsync<SshException>(async () =>
			await SshMonitorCodec.ReadAsync(channel, SshMonitorSender.NetworkProcess, TestContext.Current.CancellationToken));

		Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 64 * 1024);
	}

	// A header or a body that stops early is not a message.
	[Theory]
	[InlineData(1)]
	[InlineData(SshMonitorCodec.HEADER_LENGTH - 1)]
	[InlineData(SshMonitorCodec.HEADER_LENGTH + 1)]
	[Trait("Case", "TC-MONITOR-008")]
	public async Task Message_CutOff_IsRefused(int kept)
	{
		byte[] frame = MonitorSamples.Encode(MonitorSamples.Of(SshMonitorMessageType.KexMessage));
		using MemoryStream channel = new(frame, 0, kept);

		_ = await Assert.ThrowsAsync<SshException>(async () =>
			await SshMonitorCodec.ReadAsync(channel, SshMonitorSender.NetworkProcess, TestContext.Current.CancellationToken));
	}

	// The end of the channel between messages is not an error.
	[Fact]
	[Trait("Case", "TC-MONITOR-009")]
	public async Task Channel_AtItsEnd_GivesNoMessage()
	{
		using MemoryStream channel = new();

		Assert.Null(await SshMonitorCodec.ReadAsync(channel, SshMonitorSender.NetworkProcess, TestContext.Current.CancellationToken));
	}

	// Every request with a byte more than its fields is refused.
	[Theory]
	[MemberData(nameof(CodecTests.Types), MemberType = typeof(CodecTests))]
	[Trait("Case", "TC-MONITOR-010")]
	public void Message_WithBytesLeft_IsRefused(byte type)
	{
		byte[] body = [.. MonitorSamples.Encode(MonitorSamples.Of((SshMonitorMessageType)type)).AsSpan(SshMonitorCodec.HEADER_LENGTH), 0];

		_ = Assert.Throws<SshException>(() => MonitorSamples.Decode(MonitorSamples.Frame((SshMonitorMessageType)type, body)));
	}

	// Every body cut short is refused, wherever the cut is.
	[Theory]
	[MemberData(nameof(CodecTests.Types), MemberType = typeof(CodecTests))]
	[Trait("Case", "TC-MONITOR-011")]
	public void Message_WithBytesMissing_IsRefused(byte type)
	{
		byte[] body = MonitorSamples.Encode(MonitorSamples.Of((SshMonitorMessageType)type))[SshMonitorCodec.HEADER_LENGTH..];

		for (int length = 0; length < body.Length; length++)
		{
			byte[] cut = body[..length];
			_ = Assert.Throws<SshException>(() => MonitorSamples.Decode(MonitorSamples.Frame((SshMonitorMessageType)type, cut)));
		}
	}

	// A length or a count inside a message that says more than the message holds spends nothing.
	[Theory]
	[InlineData(uint.MaxValue)]
	[InlineData(0x7FFF_FFFFu)]
	[InlineData(200u)]
	[Trait("Case", "TC-MONITOR-012")]
	public void InnerLength_BeyondTheMessage_IsRefusedWithoutABuffer(uint length)
	{
		byte[] frame = MonitorSamples.Frame(SshMonitorMessageType.KexMessage, Number(length));
		byte[] list = MonitorSamples.Frame(SshMonitorMessageType.HostKeyProof, [1, .. Number(length)]);
		WarmUp();
		long before = GC.GetAllocatedBytesForCurrentThread();

		_ = Assert.Throws<SshException>(() => MonitorSamples.Decode(frame));
		_ = Assert.Throws<SshException>(() => MonitorSamples.Decode(list));

		Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 64 * 1024);
	}

	// A count within its maximum but beyond what is left is refused too.
	[Fact]
	[Trait("Case", "TC-MONITOR-013")]
	public void Count_BeyondWhatIsLeft_IsRefused() => AssertRefused(SshMonitorMessageType.AuthInteractiveAnswer, Number(SshMonitorMaximum.PROMPTS));

	// Values that have no meaning.
	[Fact]
	[Trait("Case", "TC-MONITOR-014")]
	public void Values_WithoutAMeaning_AreRefused()
	{
		// A boolean of 2.
		AssertRefused(SshMonitorMessageType.SessionRequest, [.. Number(1), .. Block((byte)'r'), 2, .. Block()]);

		// A choice without a name: the operation, the GSS step and the report type.
		AssertRefused(SshMonitorMessageType.Sftp, [99]);
		AssertRefused(SshMonitorMessageType.AuthGss, [0, .. Block()]);
		AssertRefused(SshMonitorMessageType.Report, [7, 0, .. Number(0)]);

		// Text that is not UTF-8 or holds NUL, and a name with a space.
		AssertRefused(SshMonitorMessageType.AuthBegin, [.. Block(0xC0, 0x80), .. Block((byte)'s')]);
		AssertRefused(SshMonitorMessageType.AuthBegin, [.. Block((byte)'a', 0), .. Block((byte)'s')]);
		AssertRefused(SshMonitorMessageType.AuthBegin, [.. Block((byte)'a'), .. Block((byte)' ')]);
		AssertRefused(SshMonitorMessageType.AuthBegin, [.. Block((byte)'a'), .. Block()]);

		// A negative offset.
		AssertRefused(SshMonitorMessageType.Sftp, [4, .. Number(1), .. Number(0x8000_0000), .. Number(0), .. Number(0), .. Number(1)]);

		// An attribute bit without a meaning.
		AssertRefused(SshMonitorMessageType.Sftp, [7, .. Number(1), .. Number(1u << 19), .. Number(0)]);

		// Empty stream data, a control character among the names of a hello and an attach without a secret.
		AssertRefused(SshMonitorMessageType.Data, [.. Number(1), 1, .. Block()]);
		AssertRefused(SshMonitorMessageType.Hello, [.. Number(1), .. Block(), .. Block(1)]);
		AssertRefused(SshMonitorMessageType.Attach, [.. Number(0), .. Block(MonitorSamples.Fill(32)), .. Number(0), .. Number(0)]);
	}

	// A field named twice cannot override the first.
	[Fact]
	[Trait("Case", "TC-MONITOR-015")]
	public void RepeatedField_IsRefused()
	{
		byte[] field = [.. Block((byte)'a'), .. Block()];

		AssertRefused(SshMonitorMessageType.Report, [1, 0, .. Number(2), .. field, .. field]);
	}

	// Text with an unpaired surrogate is not written.
	[Fact]
	[Trait("Case", "TC-MONITOR-016")]
	public void UnpairedSurrogate_IsNotWritten() =>
		Assert.Throws<SshException>(() => MonitorSamples.Encode(new SshMonitorDisconnect { Description = "\ud800" }));

	// A password read from a body that is then refused does not stay in memory.
	[Fact]
	[Trait("Case", "TC-MONITOR-030")]
	public void RefusedBody_ErasesTheSecretsItRead()
	{
		SshMonitorAuthPassword message = new();
		byte[] body = [1, .. Block(1, 2, 3), .. Block(4), 0];

		_ = Assert.Throws<SshException>(() => SshMonitorCodec.ReadBody(message, body));

		Assert.Equal([0, 0, 0], message.Password);
		Assert.Equal([0], message.NewPassword);
	}
}
