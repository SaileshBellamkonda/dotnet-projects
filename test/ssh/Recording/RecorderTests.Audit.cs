// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;

using GoldBull.Ssh.Recording.Doubles;

namespace GoldBull.Ssh.Recording;

// Recordings and the audit events that hold them to what they were.
// Specification: none (GoldBull design).
public sealed partial class RecorderTests
{
	[Fact]
	[Trait("Case", "TC-REC-006")]
	public async Task RewrittenChain_IsNoticedAgainstTheAuditEvents()
	{
		await using RecordedServer server = await RecordedServer.StartAsync(options => (options.Enabled, options.Directory) = (true, Folder), Token);
		await using ShellClient client = await ShellClient.LoginAsync(server.Connect(), Token);
		(ISshChannel channel, _) = await client.ShellAsync(Token);
		RecordedServer.Shell shell = await server.NextShellAsync(Token);
		await EchoAsync(shell, channel, "first");
		shell.Exit(0);
		await channel.Stream.CopyToAsync(Stream.Null, Token);
		byte[] recording = await File.ReadAllBytesAsync(Assert.Single(PartFiles()), Token);

		SshRecordingSummary summary = await VerifyAsync(recording);
		SshAuditEvent[] events = [.. server.Events.Where(static record => record.Type == SshAuditEventTypes.RECORDING)];
		Assert.Equal(["start", "stop"], events.Select(static record => record.Action));
		Assert.All(events, record => Assert.Equal((SshAuditOutcome.Success, summary.RecordingId, "alice"), (record.Outcome, record.Target, record.UserName)));
		Assert.Equal(Convert.ToHexStringLower(summary.Hash.Span), events[1].Properties["hash"]);
		Assert.Equal("2", events[1].Properties["frames"]);
		Assert.Equal(2, summary.Frames);

		int payload = FramesOf(recording)[0].Offset + sizeof(uint) + 1 + sizeof(ulong);
		byte[] rewritten = Rechained(Changed(recording, payload));
		SshRecordingSummary forged = await VerifyAsync(rewritten);
		Assert.NotEqual(events[1].Properties["hash"], Convert.ToHexStringLower(forged.Hash.Span));
	}

	private async Task<SshRecordingSummary> VerifyAsync(byte[] part)
	{
		using MemoryStream stream = new(part);

		return await SshRecordingReader.VerifyAsync([stream], Token);
	}

	// Computes every frame hash again, as the documented layout says, as someone who changes a recording would.
	private static byte[] Rechained(byte[] part)
	{
		byte[] copy = [.. part];
		int prefix = SshRecordingFormat.MAGIC.Length + sizeof(ushort) + sizeof(uint);
		int header = prefix + (int)BinaryPrimitives.ReadUInt32BigEndian(copy.AsSpan(prefix - sizeof(uint)));
		byte[] previous = copy[header..(header + SshRecordingFormat.HASH_LENGTH)];

		foreach ((int offset, int length) in FramesOf(part))
		{
			int hashed = length - SshRecordingFormat.HASH_LENGTH;
			previous = SHA256.HashData([.. previous, .. copy.AsSpan(offset, hashed)]);
			previous.CopyTo(copy, offset + hashed);
		}

		return copy;
	}
}
