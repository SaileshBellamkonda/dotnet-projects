// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Fuzz;

/// <summary>
/// The messages of the transport and of authentication (RFC 4253, RFC 4252, RFC 4256, RFC 8308): whatever a peer puts
/// in one, its parser returns or refuses it with an <see cref="SshException"/>.
/// </summary>
public sealed class MessageFuzzTests
{
	private const int ITERATIONS = 20_000;

	[Fact]
	public Task AuthenticationMessages() => Fuzzer.RunAsync(
		[
			Message(SshMessageNumbers.USERAUTH_REQUEST, static (ref writer) =>
			{
				writer.WriteString("alice");
				writer.WriteString("ssh-connection");
				writer.WriteString("password");
				writer.WriteBoolean(false);
				writer.WriteString("secret");
			}),
		],
		static input => SshAuthenticationMessages.ParseRequest(Read(input)),
		ITERATIONS,
		typeof(SshException));

	[Fact]
	public Task AuthenticationFailureSuccessAndBanner() => Fuzzer.RunAsync(
		[
			Message(SshMessageNumbers.USERAUTH_FAILURE, static (ref writer) =>
			{
				writer.WriteString("publickey,password");
				writer.WriteBoolean(true);
			}),
		],
		static input => SshAuthenticationMessages.ParseFailure(Read(input)),
		ITERATIONS,
		typeof(SshException));

	[Fact]
	public async Task RepliesOfTheAuthenticationMethods()
	{
		await Fuzzer.RunAsync(
			[Message(SshMessageNumbers.USERAUTH_BANNER, static (ref writer) => Texts(ref writer, "hello", "en"))],
			static input => SshAuthenticationMessages.ParseBanner(Read(input)),
			ITERATIONS,
			typeof(SshException));

		// 60 is the number of each method's own first message (RFC 4252 section 7, RFC 4256 section 3).
		await Fuzzer.RunAsync(
			[
				Message(60, static (ref writer) =>
				{
					writer.WriteString("ssh-ed25519");
					writer.WriteString("key");
				}),
			],
			static input => SshAuthenticationMessages.ParsePublicKeyAccepted(Read(input)),
			ITERATIONS,
			typeof(SshException));
		await Fuzzer.RunAsync(
			[Message(60, static (ref writer) => Texts(ref writer, "new password", "en"))],
			static input => SshAuthenticationMessages.ParsePasswordChangeRequest(Read(input)),
			ITERATIONS,
			typeof(SshException));
		await Fuzzer.RunAsync(
			[
				Message(60, static (ref writer) =>
				{
					Texts(ref writer, "name", "instruction");
					writer.WriteString("");
					writer.WriteUInt32(2);
					writer.WriteString("Password: ");
					writer.WriteBoolean(false);
					writer.WriteString("Code: ");
					writer.WriteBoolean(true);
				}),
			],
			static input => SshAuthenticationMessages.ParseInformationRequest(Read(input)),
			ITERATIONS,
			typeof(SshException));
		await Fuzzer.RunAsync(
			[
				Message(61, static (ref writer) =>
				{
					writer.WriteUInt32(2);
					writer.WriteString("one");
					writer.WriteString("two");
				}),
			],
			static input => SshAuthenticationMessages.ParseInformationResponse(Read(input)),
			ITERATIONS,
			typeof(SshException));
	}

	[Fact]
	public async Task FieldsOfTheAuthenticationMethods()
	{
		await Fuzzer.RunAsync(
			[
				Seeds.Fields(static (ref writer) =>
				{
					writer.WriteBoolean(true);
					writer.WriteString("rsa-sha2-256");
					writer.WriteString("key");
					writer.WriteString("signature");
				}),
			],
			static input => SshAuthenticationFields.ParsePublicKey(input),
			ITERATIONS,
			typeof(SshException));
		await Fuzzer.RunAsync(
			[
				Seeds.Fields(static (ref writer) =>
				{
					writer.WriteBoolean(true);
					writer.WriteString("old");
					writer.WriteString("new");
				}),
			],
			static input => SshAuthenticationFields.ParsePassword(input),
			ITERATIONS,
			typeof(SshException));
		await Fuzzer.RunAsync(
			[
				Seeds.Fields(static (ref writer) =>
				{
					Texts(ref writer, "ssh-rsa", "key");
					Texts(ref writer, "host.example", "alice");
					writer.WriteString("signature");
				}),
			],
			static input => SshAuthenticationFields.ParseHostBased(input),
			ITERATIONS,
			typeof(SshException));
		await Fuzzer.RunAsync(
			[Seeds.Fields(static (ref writer) => Texts(ref writer, "en", "pam"))],
			static input => SshAuthenticationFields.ParseKeyboardInteractive(input),
			ITERATIONS,
			typeof(SshException));
	}

	[Fact]
	public async Task NegotiationAndTransportMessages()
	{
		await Fuzzer.RunAsync(
			[
				Seeds.Join(
					[SshMessageNumbers.KEXINIT],
					new byte[16],
					Seeds.Fields(static (ref writer) =>
					{
						for (int list = 0; list < 10; list++)
						{
							writer.WriteString("curve25519-sha256,ecdh-sha2-nistp256");
						}

						writer.WriteBoolean(false);
						writer.WriteUInt32(0);
					})),
			],
			static input => SshKeyExchangeInit.Parse(input),
			ITERATIONS,
			typeof(SshException));
		await Fuzzer.RunAsync(
			[
				Message(SshMessageNumbers.EXT_INFO, static (ref writer) =>
				{
					writer.WriteUInt32(2);
					Texts(ref writer, "server-sig-algs", "rsa-sha2-256,ssh-ed25519");
					Texts(ref writer, "no-flow-control", "p");
				}),
			],
			static input => _ = SshExtensionInfo.Parse(input).ReadServerSignatureAlgorithms(),
			ITERATIONS,
			typeof(SshException));
		await Fuzzer.RunAsync(
			[
				Message(SshMessageNumbers.DISCONNECT, static (ref writer) =>
				{
					writer.WriteUInt32(11);
					Texts(ref writer, "bye", "en");
				}),
			],
			static input => SshTransportMessages.ParseDisconnect(input),
			ITERATIONS,
			typeof(SshException));
		await Fuzzer.RunAsync(
			[Message(SshMessageNumbers.SERVICE_REQUEST, static (ref writer) => writer.WriteString("ssh-userauth"))],
			static input => SshTransportMessages.ParseServiceRequest(input),
			ITERATIONS,
			typeof(SshException));
		await Fuzzer.RunAsync(
			[Message(SshMessageNumbers.SERVICE_ACCEPT, static (ref writer) => writer.WriteString("ssh-userauth"))],
			static input => SshTransportMessages.ParseServiceAccept(input),
			ITERATIONS,
			typeof(SshException));
	}

	private static SshMessage Read(byte[] input) => input.Length == 0
		? new SshMessage(0, ReadOnlyMemory<byte>.Empty)
		: new SshMessage(input[0], input.AsMemory(1));

	private static byte[] Message(byte number, Seeds.Writing fields) => Seeds.Join([number], Seeds.Fields(fields));

	private static void Texts(ref SshDataWriter writer, string first, string second)
	{
		writer.WriteString(first);
		writer.WriteString(second);
	}
}
