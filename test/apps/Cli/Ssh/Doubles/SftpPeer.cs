// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Apps.Cli.Ssh.Doubles;

/// <summary>An SFTP server of the libraries on a loopback port, with a new host key, for one user with a password.</summary>
internal sealed class SftpPeer : IAsyncDisposable
{
	public const string PASSWORD = "correct horse";

	private const string OWNER = "test";

	private readonly ServiceProvider _provider;
	private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
	private readonly SshEcdsaPrivateKey _hostKey;
	private readonly Passwords _passwords;
	private readonly Keys _keys = new();

	private SftpPeer(Loopback loopback, string password, string? root, ISshSftpFileSystemProvider? files)
	{
		Port = loopback.Port;
		Fingerprint = TestKeys.Fingerprint(TestKeys.Blob(_key));
		_hostKey = new SshEcdsaPrivateKey(_key);
		_passwords = new Passwords(password);

		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer();
		builder.UseListener(OWNER, loopback);
		builder.AddHostKey(OWNER, "test", _hostKey);
		builder.UsePasswordVerifier(OWNER, _passwords);
		builder.UsePublicKeyVerifier(OWNER, _keys);
		builder.AddAuthorizationPolicy(OWNER, "test", new AllowEverything());
		builder.AddPathPolicy(OWNER, "test", new AllowEverything());
		builder.ConfigureChannels(channels =>
		{
			channels.AddSftpServer(OWNER, static options => options.Enabled = true);

			if (files is null)
			{
				channels.UseSftpLocalFileSystem(OWNER, root!);
			}
			else
			{
				channels.UseSftpFileSystem(OWNER, files);
			}
		});
		_provider = services.BuildServiceProvider();
	}

	public int Port { get; }

	/// <summary>Gets the fingerprint of the host key.</summary>
	public string Fingerprint { get; }

	public string Destination => $"alice@127.0.0.1:{Port}";

	/// <summary>Gets how many passwords the server was given.</summary>
	public int PasswordAttempts => _passwords.Attempts;

	/// <summary>Lets the user in with a key, besides the password.</summary>
	public void Accept(byte[] blob) => _keys.Blob = blob;

	public static async Task<SftpPeer> StartAsync(
		Loopback loopback,
		CancellationToken cancellationToken,
		string? root = null,
		ISshSftpFileSystemProvider? files = null,
		string password = PASSWORD)
	{
		SftpPeer peer = new(loopback, password, root, files);
		peer._provider.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in peer._provider.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken).ConfigureAwait(false);
		}

		return peer;
	}

	public async ValueTask DisposeAsync()
	{
		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StopAsync(new CancellationToken(canceled: true)).ConfigureAwait(false);
		}

		await _provider.DisposeAsync().ConfigureAwait(false);
		_hostKey.Dispose();
		_key.Dispose();
	}

	private sealed class Passwords(string password) : ISshPasswordVerifier
	{
		private int _attempts;

		public int Attempts => _attempts;

		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default)
		{
			Interlocked.Increment(ref _attempts);

			return ValueTask.FromResult(new SshPasswordVerification
			{
				Status = attempt.Password.Span.SequenceEqual(password) ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected,
			});
		}

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });
	}

	private sealed class Keys : ISshPublicKeyVerifier
	{
		public byte[]? Blob { get; set; }

		public ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPublicKeyVerification { Accepted = Blob is not null && attempt.PublicKey.Blob.Span.SequenceEqual(Blob) });
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated in the constructor.")]
	private sealed class AllowEverything : ISshAuthorizationPolicy, ISshPathPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshAuthorizationDecision.Allow);

		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshPathRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshAuthorizationDecision.Allow);
	}
}
