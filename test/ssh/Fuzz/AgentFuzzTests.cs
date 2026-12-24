// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Security.Cryptography;

using GoldBull.Ssh.Agent;

namespace GoldBull.Ssh.Fuzz;

/// <summary>
/// The agent protocol (RFC 9987) from both ends: the agent answers or drops whatever a client sends and never fails, and
/// the client takes a reply of the agent or refuses it with an <see cref="SshKeyException"/>.
/// </summary>
public sealed class AgentFuzzTests
{
	[Fact]
	public async Task RequestsToTheAgent()
	{
		using ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		ECParameters curve = ecdsa.ExportParameters(includePrivateParameters: true);
		byte[] blob = Seeds.Ecdsa.PublicKey.Blob.ToArray();
		await using SshAgent agent = new(Seeds.Registry, new SshAgentOptions { TimeProvider = NoDelay.Instance });

		byte[] add = Request(17, Seeds.Fields((ref writer) =>
		{
			writer.WriteString("ecdsa-sha2-nistp256");
			writer.WriteString("nistp256");
			writer.WriteString(Seeds.Join([4], curve.Q.X!, curve.Q.Y!));
			writer.WriteMpint(new BigInteger(curve.D!, isUnsigned: true, isBigEndian: true));
			writer.WriteString("comment");
		}));
		byte[] constrained = Seeds.Join(add, [1, 0, 0, 0, 60, 2]);
		constrained = Request(25, constrained[5..]);

		await Fuzzer.RunAsync(
			[
				Seeds.Join(add, Request(11, []), Request(13, Seeds.Fields((ref writer) =>
				{
					writer.WriteString(blob);
					writer.WriteString("data to sign");
					writer.WriteUInt32(0);
				}))),
				constrained,
				Seeds.Join(
					Request(22, Seeds.Fields(static (ref writer) => writer.WriteString("secret"))),
					Request(23, Seeds.Fields(static (ref writer) => writer.WriteString("secret")))),
				Seeds.Join(Request(18, Seeds.Fields((ref writer) => writer.WriteString(blob))), Request(19, [])),
				Request(20, Seeds.Fields(static (ref writer) =>
				{
					writer.WriteString("token");
					writer.WriteString("1234");
				})),
				Request(27, Seeds.Fields(static (ref writer) => writer.WriteString("query"))),
				Request(27, Seeds.Fields((ref writer) =>
				{
					writer.WriteString("session-bind@openssh.com");
					writer.WriteString(blob);
					writer.WriteString("session");
					writer.WriteString("signature");
					writer.WriteBoolean(false);
				})),
			],
			async (input, token) =>
			{
				await using Duplex client = new(input);
				await agent.ServeAsync(client, token);
			},
			5_000);
	}

	[Fact]
	public Task RepliesOfAnAgent()
	{
		byte[] blob = Seeds.Ecdsa.PublicKey.Blob.ToArray();

		return Fuzzer.RunAsync(
			[
				Request(12, Seeds.Fields((ref writer) =>
				{
					writer.WriteUInt32(2);
					writer.WriteString(blob);
					writer.WriteString("first");
					writer.WriteString(blob);
					writer.WriteString("second");
				})),
			],
			static async (input, token) =>
			{
				await using SshAgentClient client = new(new Connector(input));

				_ = await client.GetIdentitiesAsync(token);
			},
			20_000,
			typeof(SshKeyException));
	}

	// Length, type and contents.
	private static byte[] Request(byte type, byte[] contents) =>
		Seeds.Join(Seeds.Fields((ref writer) => writer.WriteUInt32((uint)contents.Length + 1)), [type], contents);

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client disposes the connection it is given.")]
	private sealed class Connector(byte[] reply) : ISshAgentConnector
	{
		public ValueTask<ISshDuplex> ConnectAsync(CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ISshDuplex>(new Duplex(reply));
	}
}
