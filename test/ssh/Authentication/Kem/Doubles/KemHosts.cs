// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;

using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.TestKit.Peers;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Authentication.Kem.Doubles;

/// <summary>A server of the server library, which by default knows no key and accepts one password.</summary>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The container and the fields own what is made.")]
internal sealed class KemServer : IAsyncDisposable
{
	public const string HOST = "server.example";

	private readonly ServiceProvider _provider;
	private readonly SshEcdsaPrivateKey _hostKey;

	private KemServer(ServiceProvider provider, SshEcdsaPrivateKey hostKey)
	{
		_provider = provider;
		_hostKey = hostKey;
	}

	public static async Task<KemServer> StartAsync(
		InMemoryCarrierConnector connector,
		ISshPublicKeyVerifier? keys,
		CancellationToken cancellationToken,
		CountingKemProvider? provider = null,
		CountingPassword? password = null,
		ISshAuthenticationPolicy? policy = null,
		TimeProvider? time = null,
		bool kem = true,
		ISshAuthorizedKeyStore? store = null,
		RecordingAuthorization? authorization = null,
		Action<SshKemAuthenticationOptions>? configure = null)
	{
		ServiceCollection services = new();

		if (time is not null)
		{
			services.AddSingleton(time);
		}

		if (provider is not null)
		{
			services.AddSingleton<ISshKemProvider>(provider);
		}

		SshEcdsaPrivateKey hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		ISshServerBuilder builder = services.AddSshServer();
		builder.UseListener("tests", new ConnectorListener(connector));
		builder.AddHostKey("tests", "test", hostKey);

		if (keys is not null)
		{
			builder.UsePublicKeyVerifier("tests", keys);
		}

		if (store is not null)
		{
			builder.ConfigureAuthentication(authentication => authentication.UseAuthorizedKeyStore("tests", store));
		}

		builder.UsePasswordVerifier("tests", password ?? new CountingPassword());
		builder.AddAuthorizationPolicy("tests", "test", authorization ?? new RecordingAuthorization());

		if (policy is not null)
		{
			builder.UseAuthenticationPolicy("tests", policy);
		}

		if (kem)
		{
			builder.AddKemAuthentication("tests", configure);
		}

		ServiceProvider built = services.BuildServiceProvider();
		built.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in built.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken).ConfigureAwait(false);
		}

		return new KemServer(built, hostKey);
	}

	public async ValueTask DisposeAsync()
	{
		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StopAsync(new CancellationToken(canceled: true)).ConfigureAwait(false);
		}

		await _provider.DisposeAsync().ConfigureAwait(false);
		_hostKey.Dispose();
	}
}

/// <summary>A client of the client library with the given credentials.</summary>
internal sealed class KemClient : IAsyncDisposable
{
	private readonly ServiceProvider _provider;

	public KemClient(InMemoryCarrierConnector connector, params string[] allowed)
	{
		ServiceCollection services = new();
		ISshClientBuilder builder = services.AddSshClient();
		builder.ConfigureTransport(transport => transport.UseCarrierConnector("tests", connector));
		builder.UpdateAuthenticationOptions("tests", options =>
		{
			foreach (string method in allowed)
			{
				options.AllowedMethods.Add(method);
			}
		});
		_provider = services.BuildServiceProvider();
	}

	public Task<ISshConnection> ConnectAsync(CancellationToken cancellationToken, params ISshClientAuthenticationMethod[] methods) =>
		_provider.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = KemServer.HOST,
				Port = 22,
				UserName = KemWire.USER,
				HostTrust = new SshHostTrust { Verifier = new TrustingVerifier() },
				Credentials = new SshCredentialSet { Methods = methods },
			},
			cancellationToken).AsTask();

	public ValueTask DisposeAsync() => _provider.DisposeAsync();
}

/// <summary>A transport that speaks <c>publickey-kem</c> by hand.</summary>
internal sealed class KemPeer : IAsyncDisposable
{
	private readonly ServiceProvider _provider;

	private KemPeer(ServiceProvider provider, SshTransport transport)
	{
		_provider = provider;
		Transport = transport;
	}

	public SshTransport Transport { get; }

	public static async Task<KemPeer> ConnectAsync(InMemoryCarrierConnector connector, CancellationToken cancellationToken)
	{
		ServiceCollection services = new();
		services.AddSsh();
		ServiceProvider provider = services.BuildServiceProvider();
		SshClientTransportOptions options = new()
		{
			Registry = provider.GetRequiredService<ISshRegistry>(),
			HostName = KemServer.HOST,
			HostKeyVerifier = new TrustingVerifier(),
		};
		ISshCarrier carrier = await connector.ConnectAsync(new DnsEndPoint(KemServer.HOST, 22), cancellationToken).ConfigureAwait(false);
		SshTransport transport = await SshTransport.ConnectAsync(carrier, options, cancellationToken).ConfigureAwait(false);
		await transport.RequestServiceAsync("ssh-userauth", cancellationToken).ConfigureAwait(false);

		return new KemPeer(provider, transport);
	}

	public ValueTask SendAsync(SshMessage message, CancellationToken cancellationToken) => Transport.SendAsync(message, cancellationToken);

	public async Task<SshMessage> ReceiveAsync(CancellationToken cancellationToken)
	{
		SshMessage message = await Transport.ReceiveAsync(cancellationToken).ConfigureAwait(false);

		return message with { Body = message.Body.ToArray() };
	}

	/// <summary>Sends a request and returns the ciphertext of the challenge, which must echo it.</summary>
	public async Task<byte[]> ChallengeAsync(KemKey key, CancellationToken cancellationToken)
	{
		await SendAsync(KemWire.Request(key.Algorithm, key.Blob), cancellationToken).ConfigureAwait(false);
		SshMessage challenge = await ReceiveAsync(cancellationToken).ConfigureAwait(false);
		Assert.Equal(KemWire.CHALLENGE, challenge.Number);
		PeerDataReader reader = new(challenge.Body);
		Assert.Equal(key.Algorithm, reader.ReadText());
		Assert.Equal(key.Blob, reader.ReadString().ToArray());
		byte[] ciphertext = reader.ReadString().ToArray();
		Assert.Equal(0, reader.Remaining);
		Assert.Equal(key.CiphertextLength, ciphertext.Length);

		return ciphertext;
	}

	/// <summary>Makes the right response to a challenge.</summary>
	public SshMessage Answer(KemKey key, byte[] ciphertext) =>
		KemWire.Response(KemWire.Confirm(key.Decapsulate(ciphertext), Transport.SessionId, key.Algorithm, key.Blob, ciphertext));

	public async Task<SshAuthenticationFailure> ExpectFailureAsync(CancellationToken cancellationToken) =>
		SshAuthenticationMessages.ParseFailure(await ReceiveAsync(cancellationToken).ConfigureAwait(false));

	public async Task ExpectDisconnectAsync(SshDisconnectReason reason, CancellationToken cancellationToken)
	{
		SshDisconnectedException seen = await Assert.ThrowsAsync<SshDisconnectedException>(
			() => ReceiveAsync(cancellationToken)).ConfigureAwait(false);
		Assert.Equal(reason, seen.Disconnect?.Reason);
	}

	public async ValueTask DisposeAsync()
	{
		await Transport.DisposeAsync().ConfigureAwait(false);
		await _provider.DisposeAsync().ConfigureAwait(false);
	}
}

/// <summary>A server made from the protocol library, which answers a KEM request with whatever the test says.</summary>
internal sealed class RawKemServer : IAsyncDisposable
{
	private readonly ServiceProvider _provider;
	private readonly SshEcdsaPrivateKey _hostKey;
	private SshTransport? _transport;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	public RawKemServer()
	{
		ServiceCollection services = new();
		services.AddSsh();
		_provider = services.BuildServiceProvider();
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));
	}

	public SshTransport Transport => _transport ?? throw new InvalidOperationException("No client yet.");

	/// <summary>Takes a client to its first KEM request, refusing any request before it.</summary>
	public async Task<SshAuthenticationRequest> AcceptKemRequestAsync(InMemoryCarrierConnector connector, CancellationToken cancellationToken)
	{
		SshServerTransportOptions options = new() { Registry = _provider.GetRequiredService<ISshRegistry>(), HostKeys = [_hostKey] };
		InMemoryCarrier carrier = await connector.AcceptAsync(cancellationToken).ConfigureAwait(false);
		_transport = await SshTransport.AcceptAsync(carrier, options, cancellationToken).ConfigureAwait(false);
		await _transport.AcceptServiceAsync(cancellationToken).ConfigureAwait(false);

		while (true)
		{
			SshAuthenticationRequest request = SshAuthenticationMessages.ParseRequest(await _transport.ReceiveAsync(cancellationToken).ConfigureAwait(false));

			if (request.MethodName == KemWire.METHOD)
			{
				return request with { MethodFields = request.MethodFields.ToArray() };
			}

			await _transport.SendAsync(SshAuthenticationMessages.Failure([KemWire.METHOD, "password"], partialSuccess: false), cancellationToken).ConfigureAwait(false);
		}
	}

	public async ValueTask DisposeAsync()
	{
		if (_transport is not null)
		{
			await _transport.DisposeAsync().ConfigureAwait(false);
		}

		await _provider.DisposeAsync().ConfigureAwait(false);
		_hostKey.Dispose();
	}
}

/// <summary>Trusts every host key.</summary>
internal sealed class TrustingVerifier : ISshHostKeyVerifier
{
	public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
}

/// <summary>A policy that wants every method of one sequence.</summary>
internal sealed class SequencePolicy(params IReadOnlyList<string> sequence) : ISshAuthenticationPolicy
{
	public ValueTask<SshAuthenticationRequirement> GetRequirementAsync(string userName, EndPoint? remoteEndPoint, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new SshAuthenticationRequirement { Sequences = [sequence] });
}
