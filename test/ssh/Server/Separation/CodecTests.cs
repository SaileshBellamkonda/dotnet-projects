// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>Every message of the monitor protocol survives the codec, and every field has a fixed maximum.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CodecTests
{
	// Each bounded field or list: a message with the field at a length, and the maximum of the field.
	private static readonly Dictionary<string, (Func<int, SshMonitorMessage> Make, int Maximum)> s_fields = new(StringComparer.Ordinal)
	{
		["user name"] = (n => new SshMonitorAuthBegin { UserName = new string('a', n), ServiceName = "s" }, SshMonitorMaximum.USER),
		["service name"] = (n => new SshMonitorAuthBegin { ServiceName = new string('a', n) }, SshMonitorMaximum.NAME),
		["client identification"] = (n => new SshMonitorKexStart { ClientIdentification = MonitorSamples.Fill(n), ClientInit = [1] }, SshMonitorMaximum.IDENTIFICATION),
		["client KEXINIT"] = (n => new SshMonitorKexStart { ClientIdentification = [1], ClientInit = MonitorSamples.Fill(n) }, SshMonitorMaximum.KEX),
		["kex message"] = (n => new SshMonitorKexMessage { Payload = MonitorSamples.Fill(n) }, SshMonitorMaximum.KEX),
		["key blob"] = (n => new SshMonitorAuthKeyQuery { Algorithm = "a", KeyBlob = MonitorSamples.Fill(n) }, SshMonitorMaximum.KEY_BLOB),
		["signature"] = (n => new SshMonitorAuthPublicKey { Algorithm = "a", KeyBlob = [1], Signature = MonitorSamples.Fill(n) }, SshMonitorMaximum.SIGNATURE),
		["client host"] = (n => new SshMonitorAuthHostBased { Algorithm = "a", KeyBlob = [1], ClientHost = new string('a', n), Signature = [1] }, SshMonitorMaximum.HOST),
		["client user"] = (n => new SshMonitorAuthHostBased { Algorithm = "a", KeyBlob = [1], ClientUser = new string('a', n), Signature = [1] }, SshMonitorMaximum.USER),
		["password"] = (n => new SshMonitorAuthPassword { Password = MonitorSamples.Fill(n) }, SshMonitorMaximum.PASSWORD),
		["answers"] = (n => new SshMonitorAuthInteractiveAnswer { Answers = [.. Enumerable.Repeat(Array.Empty<byte>(), n)] }, SshMonitorMaximum.PROMPTS),
		["GSS token"] = (n => new SshMonitorAuthGss { Data = MonitorSamples.Fill(n) }, SshMonitorMaximum.TOKEN),
		["method fields"] = (n => new SshMonitorAuthCustom { Method = "m", Fields = MonitorSamples.Fill(n) }, SshMonitorMaximum.FIELDS),
		["connect host"] = (n => new SshMonitorOpenConnect { ChannelType = "c", Host = new string('a', n) }, SshMonitorMaximum.PATH),
		["request data"] = (n => new SshMonitorSessionRequest { RequestName = "r", Data = MonitorSamples.Fill(n) }, SshMonitorMaximum.REQUEST_DATA),
		["path"] = (n => new SshMonitorSftp { Operation = SshMonitorSftpOperation.RemoveFile, Path = new string('a', n) }, SshMonitorMaximum.PATH),
		["written data"] = (n => new SshMonitorSftp { Operation = SshMonitorSftpOperation.WriteFile, Data = MonitorSamples.Fill(n) }, SshMonitorMaximum.DATA),
		["read length"] = (n => new SshMonitorSftp { Operation = SshMonitorSftpOperation.ReadFile, Length = n }, SshMonitorMaximum.DATA),
		["stream data"] = (n => new SshMonitorData { Data = MonitorSamples.Fill(n) }, SshMonitorMaximum.DATA),
		["cookie"] = (n => new SshMonitorX11Forward { AuthenticationProtocol = "p", Cookie = new string('a', n) }, SshMonitorMaximum.COOKIE),
		["secrets"] = (n => new SshMonitorAttach { Secrets = [.. Enumerable.Repeat(MonitorSamples.Fill(32), n)] }, SshMonitorMaximum.CANDIDATES),
		["key options"] = (n => new SshMonitorKeyAdd { KeyBlob = [1], Options = [.. Enumerable.Range(0, n).Select(static _ => new SshMonitorKeyOption())] }, SshMonitorMaximum.KEY_OPTIONS),
		["option value"] = (n => new SshMonitorKeyAdd { KeyBlob = [1], Options = [new SshMonitorKeyOption { Value = MonitorSamples.Fill(n) }] }, SshMonitorMaximum.OPTION_VALUE),
		["host keys"] = (n => new SshMonitorHostKeyProof { Keys = [.. Enumerable.Repeat(MonitorSamples.Fill(1), n)] }, SshMonitorMaximum.HOST_KEYS),
		["report fields"] = (n => new SshMonitorReport { Fields = [.. Enumerable.Range(0, n).Select(static i => new SshMonitorField { Name = $"f{i}" })] }, SshMonitorMaximum.REPORT_FIELDS),
		["report value"] = (n => new SshMonitorReport { Fields = [new SshMonitorField { Name = "f", Value = new string('a', n) }] }, SshMonitorMaximum.REPORT_VALUE),
		["description"] = (n => new SshMonitorDisconnect { Description = new string('a', n) }, SshMonitorMaximum.TEXT),
		["directory entries"] = (n => new SshMonitorSftpResult { Entries = [.. Enumerable.Range(0, n).Select(static _ => new SshMonitorEntry())] }, SshMonitorMaximum.ENTRIES),
		["methods"] = (n => new SshMonitorAuthResult { Methods = [.. Enumerable.Repeat("m", n)] }, SshMonitorMaximum.METHODS),
		["prompts"] = (n => new SshMonitorAuthPrompt { Prompts = [.. Enumerable.Range(0, n).Select(static _ => new SshMonitorPrompt())] }, SshMonitorMaximum.PROMPTS),
	};

	public static TheoryData<byte> Types => [.. Enum.GetValues<SshMonitorMessageType>().Select(static type => (byte)type)];

	public static TheoryData<byte> Operations => [.. Enum.GetValues<SshMonitorSftpOperation>().Select(static operation => (byte)operation)];

	public static TheoryData<string> Fields => [.. s_fields.Keys];

	// Every type has a layout: what is read back equals what was written, field by field and byte by byte.
	[Theory]
	[MemberData(nameof(Types))]
	[Trait("Case", "TC-MONITOR-001")]
	public void Message_ReadBack_EqualsWhatWasWritten(byte type)
	{
		SshMonitorMessage message = MonitorSamples.Of((SshMonitorMessageType)type);
		byte[] frame = MonitorSamples.Encode(message);

		SshMonitorMessage read = MonitorSamples.Decode(frame);

		Assert.IsType(message.GetType(), read);
		Assert.Equivalent(message, read, strict: true);
		Assert.Equal(frame, MonitorSamples.Encode(read));
	}

	// Each file operation has its own layout.
	[Theory]
	[MemberData(nameof(Operations))]
	[Trait("Case", "TC-MONITOR-002")]
	public void FileOperation_ReadBack_EqualsWhatWasWritten(byte operation)
	{
		SshMonitorSftp message = new() { Operation = (SshMonitorSftpOperation)operation };
		byte[] empty = MonitorSamples.Encode(message);

		byte[] again = MonitorSamples.Encode(MonitorSamples.Decode(empty));

		Assert.Equal(empty, again);
	}

	// A field at its maximum passes both ways; one more is not written.
	[Theory]
	[MemberData(nameof(Fields))]
	[Trait("Case", "TC-MONITOR-003")]
	public void Field_AtItsMaximum_PassesAndOneMoreDoesNot(string field)
	{
		(Func<int, SshMonitorMessage> make, int maximum) = s_fields[field];
		byte[] frame = MonitorSamples.Encode(make(maximum));

		_ = MonitorSamples.Decode(frame);

		_ = Assert.Throws<SshException>(() => MonitorSamples.Encode(make(maximum + 1)));
	}

	// Secrets are overwritten by the message that holds them.
	[Fact]
	[Trait("Case", "TC-MONITOR-004")]
	public void Erase_OverwritesWhatIsSecret()
	{
		SshMonitorAuthPassword password = new() { Password = [1, 2], NewPassword = [3] };

		password.Erase();

		Assert.Equal([0, 0], password.Password);
		Assert.Equal([0], password.NewPassword);
	}

	// No request that may come after login has a field for a user name.
	[Fact]
	[Trait("Case", "TC-MONITOR-005")]
	public void RequestsAfterLogin_HaveNoUserName()
	{
		SshMonitorMessageType[] after = [.. Enum.GetValues<SshMonitorMessageType>()
			.Where(static type => type is >= SshMonitorMessageType.OpenSession and <= SshMonitorMessageType.HostKeyProof)];

		IEnumerable<string> names = after.SelectMany(static type => MonitorSamples.Of(type).GetType().GetProperties().Select(static property => property.Name));

		Assert.DoesNotContain(names, static name => name.Contains("User", StringComparison.Ordinal));
	}
}
