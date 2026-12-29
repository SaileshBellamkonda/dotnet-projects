// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Certificates.Types.Doubles;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Features;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>
/// An authority, a server that trusts it and clients that present certificates.
/// </summary>
[SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "Public test classes derive from it.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "What is made goes into the list the test disposes.")]
public abstract class CertificateTestBase : IAsyncLifetime
{
	private protected const string OWNER = "tests";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly List<IAsyncDisposable> _owned = [];
	private readonly List<IDisposable> _keys = [];
	private SubjectKey? _authority;

	/// <summary>Sets the time every test gets.</summary>
	protected CertificateTestBase() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	/// <summary>Gets the token of the test.</summary>
	/// <value>Cancelled after thirty seconds.</value>
	protected CancellationToken Token => _timeout.Token;

	/// <summary>Gets the clock of the verifiers.</summary>
	/// <value>It starts at 1970 and moves only when a test moves it.</value>
	protected ManualTimeProvider Time { get; } = new();

	private protected SubjectKey Authority => _authority ??= Own(SubjectKey.Ecdsa());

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
		for (int index = _owned.Count - 1; index >= 0; index--)
		{
			await _owned[index].DisposeAsync();
		}

		foreach (IDisposable key in _keys)
		{
			key.Dispose();
		}

		_timeout.Dispose();
	}

	private protected T Own<T>(T key)
		where T : IDisposable
	{
		_keys.Add(key);

		return key;
	}

	/// <summary>Gets trust in the authority of the test, for every principal when no scope is given.</summary>
	private protected SshCertificateTrustOptions Trust(params string[] scope)
	{
		SshCertificateAuthority authority = new() { PublicKey = Authority.PublicKey(), AllowsAnyPrincipal = scope.Length == 0 };

		foreach (string pattern in scope)
		{
			authority.Scope.Add(pattern);
		}

		SshCertificateTrustOptions options = new();
		options.Authorities.Add(authority);

		return options;
	}

	private protected async Task<CertificateServer> StartServerAsync(ServerSetup setup)
	{
		CertificateServer server = await CertificateServer.StartAsync(setup, Token);
		_owned.Add(server);

		return server;
	}

	/// <summary>Starts a server that accepts the certificates of <paramref name="options"/>.</summary>
	private protected Task<CertificateServer> StartServerAsync(SshCertificateTrustOptions? options = null) =>
		StartServerAsync(new ServerSetup { Users = new SshCertificatePublicKeyVerifier(options ?? Trust(), Time) });

	private protected ServiceProvider BuildClient(
		CertificateServer server,
		ISshHostKeyVerifier? hostKeys = null,
		bool weak = false,
		bool certificates = true,
		Action<ISshAlgorithmsBuilder>? algorithmsToo = null)
	{
		ServiceCollection services = new();
		ISshClientBuilder client = services.AddSshClient();
		client.ConfigureTransport(transport => transport.UseCarrierConnector(OWNER, server.Network));
		client.ConfigureAlgorithms(algorithms =>
		{
			if (certificates)
			{
				algorithms.AddCertificates(OWNER);
			}

			if (weak)
			{
				algorithms.AddWeakCertificateAlgorithms(OWNER);
			}

			algorithmsToo?.Invoke(algorithms);
		});
		client.ConfigureAuthentication(authentication => authentication.UseHostKeyVerifier(OWNER, hostKeys ?? new AnyHostKey()));
		ServiceProvider provider = services.BuildServiceProvider();
		_owned.Add(provider);

		return provider;
	}

	private protected async Task<ISshConnection> ConnectAsync(ServiceProvider client, string hostName, params ISshClientAuthenticationMethod[] methods)
	{
		ISshConnection connection = await client.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = hostName,
				Port = 22,
				UserName = "alice",
				Credentials = new SshCredentialSet { Methods = methods },
			},
			Token);
		_owned.Add(connection);

		return connection;
	}

	private protected Task<ISshConnection> LogOnAsync(CertificateServer server, ISshSigner signer, bool weak = false) =>
		ConnectAsync(BuildClient(server, weak: weak), "server.example.com", new SshPublicKeyAuthenticationMethod(signer));

	private protected Task<ISshConnection> LogOnAsync(CertificateServer server, TestCertificate certificate, byte[]? blob = null) =>
		LogOnAsync(server, new CertificateCredential(certificate.KeyType, blob ?? certificate.Issue(Authority), certificate.Subject));

	/// <summary>Expects USERAUTH_FAILURE: a disconnect would raise another exception.</summary>
	private protected async Task RefusedAsync(CertificateServer server, TestCertificate certificate, byte[]? blob = null) =>
		await Assert.ThrowsAsync<SshAuthenticationException>(() => LogOnAsync(server, certificate, blob));

	/// <summary>Expects success, or a failure of exactly <typeparamref name="TException"/>.</summary>
	private protected static async Task AssertOutcomeAsync<TException>(Task connecting, bool accepted)
		where TException : Exception
	{
		Exception? failure = await Record.ExceptionAsync(() => connecting).ConfigureAwait(false);

		if (accepted)
		{
			Assert.Null(failure);
		}
		else
		{
			Assert.IsType<TException>(failure);
		}
	}

	/// <summary>A user certificate of <c>alice</c> over a new key.</summary>
	private protected TestCertificate UserCertificate(SubjectKey? subject = null) => new() { Subject = subject ?? Own(SubjectKey.Ecdsa()) };

	/// <summary>A host certificate over a new key.</summary>
	private protected TestCertificate HostCertificate(params string[] principals) => new()
	{
		Subject = Own(SubjectKey.Ecdsa()),
		Role = 2,
		Principals = principals.Length > 0 ? principals : ["server.example.com"],
	};

	/// <summary>Starts a server whose host key is the certificate.</summary>
	private protected Task<CertificateServer> StartHostAsync(TestCertificate certificate) => StartServerAsync(new ServerSetup
	{
		HostKey = new CertificateCredential(certificate.KeyType, certificate.Issue(Authority), certificate.Subject),
		Users = new SshCertificatePublicKeyVerifier(Trust(), Time),
	});

	/// <summary>Connects to <paramref name="server"/> with a host key check by <paramref name="hostKeys"/>.</summary>
	private protected Task<ISshConnection> ConnectHostAsync(CertificateServer server, ISshHostKeyVerifier hostKeys, string hostName = "server.example.com")
	{
		TestCertificate user = UserCertificate();

		return ConnectAsync(
			BuildClient(server, hostKeys),
			hostName,
			new SshPublicKeyAuthenticationMethod(new CertificateCredential(user.KeyType, user.Issue(Authority), user.Subject)));
	}

	/// <summary>A verifier that takes every host key, for the tests of user certificates.</summary>
	private sealed class AnyHostKey : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
	}
}
