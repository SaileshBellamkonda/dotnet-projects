// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// The trust decision for the certificate of a server: RFC 7589 section 5 (validation or a configured match) and section 6 with RFC 9525 (the identity comes from the name that the caller gave, DNS-ID or IP-ID, never the common name).
/// </summary>
public sealed class NetConfServerTrustTests : IDisposable
{
	private readonly NetConfTestCertificates _certificates = new();

	public void Dispose() => _certificates.Dispose();

	private static NetConfTlsOptions Options(NetConfTrustMode mode, params X509Certificate2[] pinned)
	{
		NetConfTlsOptions options = new() { TrustMode = mode };
		foreach (X509Certificate2 certificate in pinned)
		{
			options.ServerCertificatePins.Add(NetConfTestCertificates.Pin(certificate));
		}

		return options;
	}

	// The chain that the TLS stack gives the callback: it holds what the server sent beside its certificate.
	private static bool Judge(NetConfTlsOptions options, string host, X509Certificate2 certificate, SslPolicyErrors errors, params X509Certificate2[] sent)
	{
		using X509Chain chain = new();
		chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
		chain.ChainPolicy.DisableCertificateDownloads = true;
		chain.ChainPolicy.ExtraStore.AddRange(sent);
		_ = chain.Build(certificate);
		return NetConfServerTrust.IsTrusted(options, host, certificate, chain, errors);
	}

	[Theory]
	[InlineData("localhost")]
	[InlineData("127.0.0.1")]
	[InlineData("::1")]
	[InlineData("[::1]")]
	[InlineData("::1%1")]
	public void System_AcceptsWhatThePlatformAccepts_ForANameOfTheCertificate(string host) =>
		Assert.True(Judge(Options(NetConfTrustMode.System), host, _certificates.SelfSigned(), SslPolicyErrors.None));

	[Theory]
	[InlineData(SslPolicyErrors.RemoteCertificateChainErrors)]
	[InlineData(SslPolicyErrors.RemoteCertificateNameMismatch)]
	public void System_RefusesEveryPlatformError(SslPolicyErrors errors) =>
		Assert.False(Judge(Options(NetConfTrustMode.System), "localhost", _certificates.SelfSigned(), errors));

	[Fact]
	public void System_RefusesAnotherName_EvenWhenThePlatformReportsNone() =>
		Assert.False(Judge(Options(NetConfTrustMode.System), "router.example", _certificates.SelfSigned(), SslPolicyErrors.None));

	// The platform falls back to the common name; RFC 9525 section 6 does not.
	[Fact]
	public void ACommonNameOnlyCertificate_IsRefused() =>
		Assert.False(Judge(Options(NetConfTrustMode.System), "router.example", _certificates.SelfSigned(commonNameOnly: true, name: "router.example"), SslPolicyErrors.None));

	// RFC 9525 section 6.4: an address is matched against the IP addresses of the certificate only.
	[Fact]
	public void AnAddressNeedsAnIpSan() =>
		Assert.False(Judge(Options(NetConfTrustMode.System), "192.0.2.1", _certificates.SelfSigned(commonNameOnly: true, name: "192.0.2.1"), SslPolicyErrors.None));

	// RFC 9525 section 6.3: a wildcard is the whole left-most label and stands for one label.
	[Theory]
	[InlineData("a.lab.example", true)]
	[InlineData("b.a.lab.example", false)]
	[InlineData("lab.example", false)]
	public void AWildcardMatchesOneLabel(string host, bool trusted) =>
		Assert.Equal(trusted, Judge(Options(NetConfTrustMode.System), host, _certificates.SelfSigned(["*.lab.example"]), SslPolicyErrors.None));

	[Theory]
	[InlineData("bad name")]
	[InlineData("")]
	[InlineData("[not-an-address]")]
	public void AnInvalidHost_IsRefusedWithoutThrowing(string host) =>
		Assert.False(Judge(Options(NetConfTrustMode.System), host, _certificates.SelfSigned(), SslPolicyErrors.None));

	// The pin identifies the key that the handshake proved, so name and period are not judged (RFC 7589 section 5, a configured match).
	[Theory]
	[InlineData(false, "localhost")]
	[InlineData(true, "localhost")]
	[InlineData(false, "router.example")]
	public void PinnedOnly_AcceptsAPinnedServerCertificate(bool expired, string host)
	{
		X509Certificate2 server = _certificates.SelfSigned(expired: expired);

		Assert.True(Judge(Options(NetConfTrustMode.PinnedOnly, server), host, server, SslPolicyErrors.RemoteCertificateChainErrors));
	}

	[Fact]
	public void PinnedOnly_RefusesAnotherKey() =>
		Assert.False(Judge(Options(NetConfTrustMode.PinnedOnly, _certificates.SelfSigned()), "localhost", _certificates.SelfSigned(), SslPolicyErrors.RemoteCertificateChainErrors));

	[Fact]
	public void PinnedOnly_AcceptsAVerifiedPathToAPinnedAuthority()
	{
		X509Certificate2 root = _certificates.Authority("netconf-root");
		X509Certificate2 intermediate = _certificates.Authority("netconf-intermediate", root);
		X509Certificate2 server = _certificates.Server(intermediate);
		NetConfTlsOptions options = Options(NetConfTrustMode.PinnedOnly, root);
		options.CheckRevocation = false;

		Assert.True(Judge(options, "localhost", server, SslPolicyErrors.RemoteCertificateChainErrors, intermediate, root));
		Assert.False(Judge(options, "router.example", server, SslPolicyErrors.RemoteCertificateChainErrors, intermediate, root));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void PinnedOnly_AcceptsAPinnedIntermediate_WhetherOrNotRevocationIsAsked(bool checkRevocation)
	{
		X509Certificate2 root = _certificates.Authority("netconf-root");
		X509Certificate2 intermediate = _certificates.Authority("netconf-intermediate", root);
		X509Certificate2 server = _certificates.Server(intermediate);
		NetConfTlsOptions options = Options(NetConfTrustMode.PinnedOnly, intermediate);
		options.CheckRevocation = checkRevocation;

		// The leaf names no list, so its status is unknown when it is asked for, with or without the root.
		Assert.Equal(!checkRevocation, Judge(options, "localhost", server, SslPolicyErrors.RemoteCertificateChainErrors, intermediate));
		Assert.Equal(!checkRevocation, Judge(options, "localhost", server, SslPolicyErrors.RemoteCertificateChainErrors, intermediate, root));
	}

	// With revocation on, the path to a pinned intermediate has to end at its root, or nothing is asked about any certificate. A certificate that the server sends along proves and hides nothing.
	[Theory]
	[InlineData(true, false, false, true)]
	[InlineData(true, true, false, false)]
	[InlineData(true, false, true, false)]
	[InlineData(false, false, false, false)]
	[InlineData(false, true, false, false)]
	public async Task TheDefault_UnderAPinnedIntermediate_JudgesRevocationUpToTheRoot(bool rootSent, bool leafRevoked, bool intermediateRevoked, bool trusted)
	{
		using RevocationLists lists = new();
		Uri rootList = lists.Address();
		Uri intermediateList = lists.Address();
		X509Certificate2 root = _certificates.Authority("netconf-root-" + Guid.NewGuid().ToString("N"));
		X509Certificate2 intermediate = _certificates.Authority("netconf-intermediate-" + Guid.NewGuid().ToString("N"), root, rootList);
		X509Certificate2 server = _certificates.Server(intermediate, revocationList: intermediateList);
		lists.Publish(rootList, root, intermediateRevoked ? intermediate : null);
		lists.Publish(intermediateList, intermediate, leafRevoked ? server : null);
		X509Certificate2 unrelated = _certificates.SelfSigned();

		X509Certificate2[] sent = rootSent ? [intermediate, root, unrelated] : [intermediate, unrelated];

		Assert.Equal(trusted, Judge(Options(NetConfTrustMode.PinnedOnly, intermediate), "localhost", server, SslPolicyErrors.RemoteCertificateChainErrors, sent));
	}

	// As on the system path, the whole path up to the root has to be judged: an authority that names no list has an unknown status.
	[Fact]
	public void TheDefault_RefusesAPinnedIntermediateWhoseOwnStatusIsUnknown()
	{
		using RevocationLists lists = new();
		Uri address = lists.Address();
		X509Certificate2 root = _certificates.Authority("netconf-root-" + Guid.NewGuid().ToString("N"));
		X509Certificate2 intermediate = _certificates.Authority("netconf-intermediate-" + Guid.NewGuid().ToString("N"), root);
		X509Certificate2 server = _certificates.Server(intermediate, revocationList: address);
		lists.Publish(address, intermediate, revoked: null);

		Assert.False(Judge(Options(NetConfTrustMode.PinnedOnly, intermediate), "localhost", server, SslPolicyErrors.RemoteCertificateChainErrors, intermediate, root));
	}

	[Theory]
	[InlineData(false, true)]
	[InlineData(true, false)]
	public void TheDefault_JudgesAPathByTheListThatTheCertificateNames(bool revoked, bool trusted)
	{
		using RevocationLists lists = new();
		Uri address = lists.Address();
		X509Certificate2 root = _certificates.Authority("netconf-root-" + Guid.NewGuid().ToString("N"));
		X509Certificate2 server = _certificates.Server(root, revocationList: address);
		lists.Publish(address, root, revoked ? server : null);

		Assert.Equal(trusted, Judge(Options(NetConfTrustMode.PinnedOnly, root), "localhost", server, SslPolicyErrors.RemoteCertificateChainErrors, root));
	}

	// The default, without the untrusted opt-in, refuses every certificate error. The chain is that of the handshake policy, revocation included, with a test root in place of the store of the system; the first case shows that
	// the same setup is accepted without an error, so that each other case is refused for its own reason.
	[Theory]
	[InlineData("none", true)]
	[InlineData("untrusted-root", false)]
	[InlineData("wrong-name", false)]
	[InlineData("common-name-only", false)]
	[InlineData("expired", false)]
	[InlineData("unknown-revocation", false)]
	public void WithoutTheOptIn_EveryCertificateErrorIsRefused(string error, bool trusted)
	{
		using RevocationLists lists = new();
		Uri address = lists.Address();
		X509Certificate2 root = _certificates.Authority("netconf-root-" + Guid.NewGuid().ToString("N"));
		Uri? list = error == "unknown-revocation" ? null : address;
		X509Certificate2 server = error switch
		{
			"common-name-only" => _certificates.Server(root, names: [], revocationList: list),
			"wrong-name" => _certificates.Server(root, names: ["other.example"], revocationList: list),
			"expired" => _certificates.Server(root, expired: true, revocationList: list),
			_ => _certificates.Server(root, revocationList: list),
		};
		lists.Publish(address, root, revoked: null);
		NetConfTlsOptions options = new();
		Assert.False(options.AllowUntrustedServerCertificate);

		using X509Chain chain = new();
		X509ChainPolicy policy = NetConfTlsConnector.CreateHandshake(options, "localhost", context: null, static (_, _, _, _) => false).CertificateChainPolicy!;
		policy.TrustMode = X509ChainTrustMode.CustomRootTrust;
		_ = policy.CustomTrustStore.Add(error == "untrusted-root" ? _certificates.Authority("netconf-other-root") : root);
		policy.ExtraStore.Add(root);
		chain.ChainPolicy = policy;
		SslPolicyErrors errors = chain.Build(server) ? SslPolicyErrors.None : SslPolicyErrors.RemoteCertificateChainErrors;

		Assert.Equal(trusted, NetConfServerTrust.IsTrusted(options, "localhost", server, chain, errors));
	}

	// Serves revocation lists on the loopback for one test.
	private sealed class RevocationLists : IDisposable
	{
		private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

		private readonly ConcurrentDictionary<string, byte[]> _lists = new(StringComparer.Ordinal);

		private readonly CancellationTokenSource _stop = new(TimeSpan.FromSeconds(30));

		private readonly Task _serving;

		internal RevocationLists()
		{
			_listener.Start();
			_serving = Task.Run(ServeAsync);
		}

		internal Uri Address() => new($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/{Guid.NewGuid():N}.crl");

		internal void Publish(Uri address, X509Certificate2 issuer, X509Certificate2? revoked)
		{
			CertificateRevocationListBuilder builder = new();
			if (revoked is not null)
			{
				builder.AddEntry(revoked);
			}

			_lists[address.AbsolutePath] = builder.Build(issuer, System.Numerics.BigInteger.One, DateTimeOffset.UtcNow.AddHours(1), HashAlgorithmName.SHA256);
		}

		public void Dispose()
		{
			_stop.Cancel();
			_serving.GetAwaiter().GetResult();
			_listener.Dispose();
			_stop.Dispose();
		}

		private async Task ServeAsync()
		{
			try
			{
				while (true)
				{
					using TcpClient client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
					NetworkStream stream = client.GetStream();
					byte[] request = new byte[4096];
					int read = await stream.ReadAsync(request, _stop.Token).ConfigureAwait(false);
					string[] line = Encoding.ASCII.GetString(request, 0, read).Split(' ');
					byte[] body = line.Length > 1 && _lists.TryGetValue(line[1], out byte[]? list) ? list : [];
					string status = body.Length == 0 ? "404 Not Found" : "200 OK";
					await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: application/pkix-crl\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n"), _stop.Token).ConfigureAwait(false);
					await stream.WriteAsync(body, _stop.Token).ConfigureAwait(false);
				}
			}
			catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException)
			{
				// The test is over, or the fetch hung up.
			}
		}
	}

	[Fact]
	public void SystemAndPinned_NeedsBoth()
	{
		X509Certificate2 server = _certificates.SelfSigned();
		NetConfTlsOptions pinned = Options(NetConfTrustMode.SystemAndPinned, server);

		Assert.True(Judge(pinned, "localhost", server, SslPolicyErrors.None));
		Assert.False(Judge(pinned, "localhost", server, SslPolicyErrors.RemoteCertificateChainErrors));
		Assert.False(Judge(pinned, "router.example", server, SslPolicyErrors.None));
		Assert.False(Judge(Options(NetConfTrustMode.SystemAndPinned, _certificates.SelfSigned()), "localhost", server, SslPolicyErrors.None));
	}

	[Theory]
	[InlineData(SslPolicyErrors.RemoteCertificateChainErrors)]
	[InlineData(SslPolicyErrors.RemoteCertificateNameMismatch)]
	[InlineData(SslPolicyErrors.RemoteCertificateChainErrors | SslPolicyErrors.RemoteCertificateNameMismatch)]
	public void AllowUntrusted_AcceptsEveryCertificateError(SslPolicyErrors errors)
	{
		NetConfTlsOptions options = new() { AllowUntrustedServerCertificate = true };

		Assert.True(Judge(options, "router.example", _certificates.SelfSigned(expired: true), errors));
		Assert.False(NetConfServerTrust.IsTrusted(options, "router.example", certificate: null, chain: null, SslPolicyErrors.RemoteCertificateNotAvailable));
	}

	[Fact]
	public void TheRefusal_IsAHostKeyFailureWithAFixedTextAndNoCause()
	{
		DeviceHostKeyException refusal = NetConfServerTrust.Refusal();

		Assert.Equal("The NETCONF server identity is not trusted.", refusal.Message);
		Assert.Null(refusal.InnerException);
	}
}
