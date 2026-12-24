// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Extensions.Experimental.Doubles;
using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.TestKit.Peers;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Extensions.Experimental;

/// <summary>Pre-authentication in the identification lines (draft-gutmann-ssh-preauth-06).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The listener holds nothing; the server disposes it.")]
public sealed class PreAuthenticationTests : IDisposable
{
	private readonly CancellationTokenSource _cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly QueueListener _listener = new();
	private readonly SshEcdsaPrivateKey _hostKey = TestKeys.Ecdsa();
	private readonly byte[] _secret = RandomNumberGenerator.GetBytes(32);

	public PreAuthenticationTests() => _cts.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _cts.Token;

	public void Dispose()
	{
		_hostKey.Dispose();
		_cts.Dispose();
	}

	[Fact]
	[Trait("Case", "TC-EXT-011")]
	public async Task ClientWithoutThePackage_GetsNoSshMessage()
	{
		TappedCarrier? clientSide = null;
		QueueConnector connector = new(_listener) { Wrap = carrier => clientSide = new TappedCarrier(carrier) };
		await using LibraryServer server = await StartAsync();
		await using LibraryClient client = new(connector);

		await Assert.ThrowsAsync<SshDisconnectedException>(() => client.ConnectAsync(Token));

		byte[] seen = clientSide!.CopySeen();
		Assert.Equal(seen.Length - 1, Array.IndexOf(seen, (byte)'\n'));
	}

	[Fact]
	[Trait("Case", "TC-EXT-012")]
	public async Task SameSecret_ProvesItInTheIdentificationLines()
	{
		TappedCarrier? clientSide = null;
		TappedCarrier? serverSide = null;
		QueueConnector connector = new(_listener) { Wrap = carrier => clientSide = new TappedCarrier(carrier) };
		_listener.Wrap = carrier => serverSide = new TappedCarrier(carrier);
		await using LibraryServer server = await StartAsync();
		await using LibraryClient client = new(connector, builder => builder.UsePreAuthentication(Ends.OWNER, options => options.Secret = _secret));

		await using ISshConnection connection = await client.ConnectAsync(Token);

		string challenge = PreAuth.Challenge(Seen.Parse(clientSide!.CopySeen()).Line);
		string answer = Seen.Parse(serverSide!.CopySeen()).Line;
		Assert.Equal(11, challenge.Length);
		Assert.Matches("^[A-Za-z0-9+/]{11}$", challenge);
		Assert.Equal($"R={PreAuth.Response(challenge, _secret)}", answer[(answer.IndexOf(' ', StringComparison.Ordinal) + 1)..].Split(',')[0]);
		Assert.Equal(Ends.USER, connection.UserName);
	}

	[Theory]
	[InlineData("right")]
	[InlineData("wrong")]
	[InlineData("short")]
	[InlineData("none")]
	[Trait("Case", "TC-EXT-013")]
	public async Task OnlyTheRightResponse_GetsAnSshMessage(string response)
	{
		await using LibraryServer server = await StartAsync();

		bool answered = await AnswersAsync(challenge => response switch
		{
			"right" => $" R={PreAuth.Response(challenge, _secret)}",
			"wrong" => $" R={PreAuth.Response(challenge, RandomNumberGenerator.GetBytes(32))}",
			"short" => $" R={PreAuth.Response(challenge, _secret)[..^1]}",
			_ => string.Empty,
		});

		Assert.Equal(response == "right", answered);
	}

	[Fact]
	[Trait("Case", "TC-EXT-014")]
	public async Task EveryChallenge_IsNew_AndAReplayIsRefused()
	{
		await using LibraryServer server = await StartAsync(lockout: 2000);
		HashSet<string> challenges = [];
		string first = string.Empty;

		for (int i = 0; i < 1000; i++)
		{
			await using ScriptedPeer peer = new(_listener.Connect());
			string challenge = PreAuth.Challenge(await ReadLineAsync(peer));
			Assert.True(challenges.Add(challenge), $"The challenge {challenge} came twice.");
			first = first.Length == 0 ? PreAuth.Response(challenge, _secret) : first;
		}

		Assert.False(await AnswersAsync(_ => $" R={first}"));
	}

	[Theory]
	[InlineData("ab+/cd12EFg")]
	[InlineData("Zm9v+YmFy/w")]
	[Trait("Case", "TC-EXT-015")]
	public async Task Client_WaitsForTheChallenge_AndAnswersItAsSent(string challenge)
	{
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		QueueConnector connector = new(_listener) { Wrap = _ => near };
		await using LibraryClient client = new(connector, builder => builder.UsePreAuthentication(Ends.OWNER, options => options.Secret = _secret));
		await using ScriptedPeer peer = new(far);
		Task<ISshConnection> connecting = client.ConnectAsync(Token);
		Task<string> line = ReadLineAsync(peer);

		Task early = await Task.WhenAny(line, Task.Delay(TimeSpan.FromMilliseconds(500), Token));
		Assert.NotSame(line, early);
		await peer.SendLineAsync($"SSH-2.0-ScriptedServer C={challenge}", Token);

		string answer = await line;
		Assert.Equal($"R={PreAuth.Response(challenge, _secret)}", answer[(answer.IndexOf(' ', StringComparison.Ordinal) + 1)..].Split(',')[0]);
		await peer.DisposeAsync();
		await Assert.ThrowsAsync<SshDisconnectedException>(() => connecting);
	}

	[Fact]
	[Trait("Case", "TC-EXT-016")]
	public void SecretShorterThanSixteenBytes_StopsTheStart()
	{
		using ServiceProvider provider = LibraryServer.Build(
			_listener,
			[_hostKey],
			builder => builder.UsePreAuthentication(Ends.OWNER, options => options.Secret = new byte[15]));

		Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());
	}

	[Fact]
	[Trait("Case", "TC-EXT-016")]
	public async Task TenFailures_LockOutTheAddress()
	{
		await using LibraryServer server = await StartAsync();

		for (int i = 0; i < 10; i++)
		{
			Assert.False(await AnswersAsync(_ => " R=AAAAAAAAAAA"));
		}

		Assert.False(await AnswersAsync(challenge => $" R={PreAuth.Response(challenge, _secret)}"));
		Assert.True(await AnswersAsync(challenge => $" R={PreAuth.Response(challenge, _secret)}", IPAddress.Parse("192.0.2.2")));
	}

	private Task<LibraryServer> StartAsync(int? lockout = null) => LibraryServer.StartAsync(
		_listener,
		[_hostKey],
		builder =>
		{
			builder.UsePreAuthentication(Ends.OWNER, options => options.Secret = _secret);

			if (lockout is int failures)
			{
				// Every connection of a test comes from one address, so the limits on new ones are raised with the lockout.
				builder.UpdateDefenceOptions(Ends.OWNER, options =>
				{
					options.LockoutFailures = failures;
					options.MaximumNewConnectionsPerSecond = failures;
					options.MaximumNewConnectionsPerSecondPerSource = failures;
					options.MaximumUnauthenticatedConnections = failures;
					options.MaximumUnauthenticatedPerSource = failures;
				});
			}
		},
		Token);

	private async Task<string> ReadLineAsync(ScriptedPeer peer) =>
		Encoding.UTF8.GetString(await peer.ReadLineAsync(Token).ConfigureAwait(false)).TrimEnd('\r', '\n');

	/// <summary>Connects, answers the challenge and says whether an SSH message came back.</summary>
	private async Task<bool> AnswersAsync(Func<string, string> comment, IPAddress? from = null)
	{
		await using ScriptedPeer peer = new(_listener.Connect(from));

		try
		{
			string challenge = PreAuth.Challenge(await ReadLineAsync(peer).ConfigureAwait(false));
			await peer.SendLineAsync(ScriptedPeer.IDENTIFICATION + comment(challenge), Token).ConfigureAwait(false);
			byte[] first = await peer.ReadPacketAsync(Token).ConfigureAwait(false);
			Assert.Equal(SshMessageNumbers.KEXINIT, first[0]);

			return true;
		}
		catch (IOException)
		{
			return false;
		}
	}
}
