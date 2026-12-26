// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Text;

using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Models;
using GoldBull.Ssh.Server.Separation.Launch;

namespace GoldBull.Ssh.Server.Accounts.Linux;

/// <summary>What passes between the server and a key reader.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("linux")]
public sealed class KeyReaderMessageTests
{
	private const string TYPE = "ssh-rsa";

	private static readonly HashSet<string> Types = new(StringComparer.Ordinal) { TYPE };

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	// RFC 4253 section 6.6: a blob starts with the name of its type.
	private static SshAuthorizedKey Key(string type, int length = 64)
	{
		byte[] blob = new byte[length];
		BinaryPrimitives.WriteInt32BigEndian(blob, type.Length);
		_ = Encoding.ASCII.GetBytes(type, blob.AsSpan(sizeof(int)));

		return new SshAuthorizedKey { Key = new SshPublicKey { KeyType = type, Blob = blob } };
	}

	private static async Task<MemoryStream> WrittenAsync(params SshAuthorizedKey[] keys)
	{
		MemoryStream stream = new();
		await SshKeyReaderMessages.WriteAsync(stream, new SshKeyReaderMessages.Reply(keys, Refusal: null, SshKeyFailure.Unspecified), Token);
		stream.Position = 0;

		return stream;
	}

	/// <summary>TC-ACCOUNTS-011: an answer keeps the expiry and the options of a key.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-011")]
	public async Task KeyReaderMessages_Reply_KeepsExpiryAndOptions()
	{
		SshAuthorizedKey key = Key(TYPE);
		SshAuthorizedKey sent = new()
		{
			Key = key.Key,
			Expires = DateTimeOffset.UnixEpoch.AddDays(30_000),
			Options = [new SshAuthorizedKeyOption("from", "10.0.0.1", IsCritical: true)],
		};
		await using MemoryStream stream = await WrittenAsync(sent);

		SshKeyReaderMessages.Reply reply = await SshKeyReaderMessages.ReadReplyAsync(stream, Types, Token);

		SshAuthorizedKey read = Assert.Single(reply.Keys);
		Assert.Equal(sent.Expires, read.Expires);
		Assert.Equal(sent.Options, read.Options);
		Assert.Equal(sent.Key.Blob.ToArray(), read.Key.Blob.ToArray());
	}

	/// <summary>TC-ACCOUNTS-012: an answer with a key type the server does not take, or a key over the size, is refused.</summary>
	/// <param name="type">The type at the start of the blob.</param>
	/// <param name="length">The length of the blob.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[Trait("Case", "TC-ACCOUNTS-012")]
	[InlineData("ssh-dss", 64)]
	[InlineData(TYPE, 16 * 1024 + 1)]
	public async Task KeyReaderMessages_UnacceptableKey_IsRefused(string type, int length)
	{
		ArgumentNullException.ThrowIfNull(type);
		await using MemoryStream stream = await WrittenAsync(Key(type, length));

		_ = await Assert.ThrowsAsync<IOException>(() => SshKeyReaderMessages.ReadReplyAsync(stream, Types, Token));
	}

	/// <summary>TC-ACCOUNTS-013: an answer that claims more than it may, or is cut short, is refused.</summary>
	/// <param name="message">The bytes of the message.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[Trait("Case", "TC-ACCOUNTS-013")]
	// A length over the limit, a negative one, a message cut short, a negative count of keys and too many keys.
	[InlineData(new byte[] { 0, 0, 0, 127 })]
	[InlineData(new byte[] { 255, 255, 255, 255 })]
	[InlineData(new byte[] { 9, 0, 0, 0, 0 })]
	[InlineData(new byte[] { 5, 0, 0, 0, 0, 255, 255, 255, 255 })]
	[InlineData(new byte[] { 5, 0, 0, 0, 0, 1, 16, 0, 0 })]
	[InlineData(new byte[] { 0, 0, 0, 0 })]
	public async Task KeyReaderMessages_Malformed_IsRefused(byte[] message)
	{
		await using MemoryStream stream = new(message);

		_ = await Assert.ThrowsAnyAsync<IOException>(() => SshKeyReaderMessages.ReadReplyAsync(stream, Types, Token));
	}

	/// <summary>TC-ACCOUNTS-014: a helper process is told its role on the command line, which has to name one.</summary>
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-014")]
	public void KeyReaderMessages_HelperArguments_NameTheRole()
	{
		string mode = SshNetworkArguments.HELPER + SshLinuxKeyReader.ROLE;

		SshNetworkArguments? read = SshNetworkArguments.Parse([SshNetworkArguments.MARKER, "1", mode, SshNetworkArguments.KEEP, ""]);

		Assert.Equal(mode, read?.Mode);
		_ = Assert.Throws<ArgumentException>(
			() => SshNetworkArguments.Parse([SshNetworkArguments.MARKER, "1", SshNetworkArguments.HELPER, SshNetworkArguments.KEEP, ""]));
	}
}
