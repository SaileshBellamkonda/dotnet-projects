// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Features;
using GoldBull.Ssh.Resume.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Resume;

/// <summary>
/// Servers, the client library with and without resume, and the resume channel written by hand.
/// </summary>
[SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "Public test classes derive from it.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "What is made goes into the list the test disposes.")]
public abstract class ResumeTestBase : IAsyncLifetime
{
	private const string PASSWORD = "correct-horse";
	private const int REPLAY = 1024 * 1024;

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly List<IAsyncDisposable> _owned = [];
	private readonly SshEcdsaPrivateKey _hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
	private readonly SshEcdsaPrivateKey _otherHostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));

	/// <summary>Sets the time every test gets.</summary>
	protected ResumeTestBase() => _timeout.CancelAfter(TimeSpan.FromMinutes(1));

	/// <summary>Gets the token of the test.</summary>
	/// <value>Cancelled after one minute.</value>
	protected CancellationToken Token => _timeout.Token;

	/// <summary>Gets the clock of the servers.</summary>
	/// <value>It moves only when a test moves it.</value>
	protected ManualTimeProvider Time { get; } = new();

	private protected Network Network { get; } = new();

	/// <inheritdoc/>
	public ValueTask InitializeAsync() => ValueTask.CompletedTask;

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await DisposeCoreAsync();
		GC.SuppressFinalize(this);
	}

	/// <summary>Disposes what the test made.</summary>
	/// <returns>A <see cref="ValueTask"/> that completes when all is disposed.</returns>
	protected virtual async ValueTask DisposeCoreAsync()
	{
		Network.Cut();

		for (int index = _owned.Count - 1; index >= 0; index--)
		{
			await _owned[index].DisposeAsync();
		}

		_hostKey.Dispose();
		_otherHostKey.Dispose();
		_timeout.Dispose();
	}

	/// <summary>Gives every test more time than the usual.</summary>
	/// <param name="time">The time from now.</param>
	protected void Allow(TimeSpan time) => _timeout.CancelAfter(time);

	private protected async Task<ResumeServer> StartServerAsync(ServerSettings? settings = null, bool otherHostKey = false)
	{
		ServerSettings chosen = settings ?? new ServerSettings();
		ResumeServer server = await ResumeServer.StartAsync(otherHostKey ? _otherHostKey : _hostKey, chosen with { TimeProvider = Time }, Token);
		_owned.Add(server);
		Network.Server ??= server;

		return server;
	}

	/// <summary>Makes the library's client, with resume unless said otherwise.</summary>
	private protected ServiceProvider BuildClient(bool resume = true, ISshExtension? announced = null, Action<ISshClientBuilder>? configure = null)
	{
		ServiceCollection services = new();
		ISshClientBuilder client = services.AddSshClient();
		client.ConfigureTransport(transport =>
		{
			transport.UseCarrierConnector(ResumeServer.OWNER, Network);

			if (announced is not null)
			{
				transport.AddExtension(ResumeServer.OWNER, announced);
			}
		});
		client.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(ResumeServer.OWNER, new KnownHosts(_hostKey.PublicKey, _otherHostKey.PublicKey)));

		if (resume)
		{
			client.AddSessionResume(ResumeServer.OWNER);
		}

		configure?.Invoke(client);
		ServiceProvider provider = services.BuildServiceProvider();
		_owned.Add(provider);

		return provider;
	}

	private protected static SshConnectionIdentity Identity(string user = "alice", string password = PASSWORD) => new()
	{
		HostName = "server.example",
		Port = 22,
		UserName = user,
		Credentials = new SshCredentialSet { Methods = [new SshPasswordAuthenticationMethod(new FixedPassword(password))] },
	};

	/// <summary>Gets an identity that logs in with another method than a password.</summary>
	private protected static SshConnectionIdentity Identity(ISshClientAuthenticationMethod method, string user = "alice") =>
		Identity(user) with { Credentials = new SshCredentialSet { Methods = [method] } };

	/// <summary>Connects a client that offers resume but drives the channel by hand.</summary>
	private protected Task<ISshConnection> ConnectRawAsync(string user = "alice", string password = PASSWORD) =>
		ConnectRawAsync(Identity(user, password));

	private protected async Task<ISshConnection> ConnectRawAsync(SshConnectionIdentity identity)
	{
		ISshClient client = BuildClient(resume: false, announced: new Announcement()).GetRequiredService<ISshClient>();
		ISshConnection connection = await client.ConnectAsync(identity, Token);
		_owned.Add(connection);

		return connection;
	}

	/// <summary>Opens a new resumable session with a shell and gives its secret.</summary>
	private protected async Task<(ISshChannel Channel, byte[] Secret)> StartRawAsync(ISshConnection connection, int replaySize = REPLAY)
	{
		ISshChannel channel = await OpenRawAsync(connection, new PeerDataWriter().WriteByte(0).WriteUInt32((uint)replaySize).ToArray(), replaySize);
		byte[] secret = new PeerDataReader(channel.PeerData).ReadString().ToArray();
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Shell(), Token));

		return (channel, secret);
	}

	/// <summary>Attaches to a session and gives its new secret.</summary>
	private protected async Task<(ISshChannel Channel, byte[] Secret)> AttachRawAsync(ISshConnection connection, byte[] secret, ulong received = 0)
	{
		byte[] next = RandomNumberGenerator.GetBytes(32);

		return (await OpenRawAsync(connection, AttachData([secret], next, received)), next);
	}

	/// <summary>Gets the open data of an attach.</summary>
	private protected static byte[] AttachData(IReadOnlyList<byte[]> candidates, byte[] next, ulong received = 0)
	{
		PeerDataWriter data = new PeerDataWriter().WriteByte(1).WriteUInt32((uint)candidates.Count);

		foreach (byte[] candidate in candidates)
		{
			data.WriteString(candidate);
		}

		return data.WriteString(next).WriteUInt64(received).ToArray();
	}

	private protected async Task<ISshChannel> OpenRawAsync(ISshConnection connection, byte[] data, int window = REPLAY) =>
		await connection.OpenChannelAsync(
			SshResumeNames.EXTENSION,
			new SshChannelOptions { Data = data, WindowSize = (uint)window, IsSession = true },
			Token);

	/// <summary>Expects the attach to be refused and gives how.</summary>
	private protected async Task<SshChannelOpenException> RefusedAsync(ISshConnection connection, byte[] secret, ulong received = 0) =>
		await Assert.ThrowsAsync<SshChannelOpenException>(async () => await AttachRawAsync(connection, secret, received));

	/// <summary>Reads exactly the bytes of <paramref name="text"/> and compares them.</summary>
	private protected async Task ExpectAsync(Stream stream, string text)
	{
		byte[] bytes = new byte[Encoding.UTF8.GetByteCount(text)];
		await stream.ReadExactlyAsync(bytes, Token);
		Assert.Equal(text, Encoding.UTF8.GetString(bytes));
	}

	private sealed class Announcement : ISshExtension
	{
		public string Name => SshResumeNames.EXTENSION;

		public ReadOnlyMemory<byte>? GetValue(SshExtensionContext context) => "1"u8.ToArray();
	}

	private sealed class FixedPassword(string password) : ISshPasswordProvider
	{
		private readonly string _password = password;

		public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(_password.ToCharArray());

		public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(null);
	}

	private sealed class KnownHosts(params SshPublicKey[] keys) : ISshKnownHostStore
	{
		private readonly SshPublicKey[] _keys = keys;

		public ValueTask<IReadOnlyList<SshKnownHost>> FindAsync(string hostName, int port, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<IReadOnlyList<SshKnownHost>>(
				[.. _keys.Select(key => new SshKnownHost { HostName = hostName, Port = port, Kind = SshKnownHostKind.Trusted, Key = key })]);

		public ValueTask AddAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask<bool> RemoveAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask<bool> ReplaceAsync(SshKnownHost current, SshKnownHost replacement, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException();
	}
}
