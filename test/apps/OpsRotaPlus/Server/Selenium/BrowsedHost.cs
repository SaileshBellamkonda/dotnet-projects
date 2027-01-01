// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;

using GoldBull.OpsRotaPlus.Notifications;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Apps.OpsRotaPlus.Server.Selenium;

// The service on a real port behind https, with a certificate made for the test, and the user "ada" at the provider.
internal sealed class BrowsedHost : IAsyncDisposable
{
	// The screens call the API of their own host, whose port is not known before it listens.
	private const string API_HOST = "api.invalid";

	private readonly TestSignIn _signIn;

	private readonly X509Certificate2 _certificate;

	private BrowsedHost(TestSignIn signIn, X509Certificate2 certificate, ServiceHost service, RecordingEmail email)
	{
		_signIn = signIn;
		_certificate = certificate;
		Service = service;
		Email = email;
	}

	public ServiceHost Service { get; }

	public RecordingEmail Email { get; }

	public Uri Address => Service.Factory.ClientOptions.BaseAddress;

	public static async Task<BrowsedHost> StartAsync(DatabaseFixture database)
	{
		TestSignIn signIn = new();
		signIn.Provider.Subject = "ada";
		X509Certificate2 certificate = TestCertificate.CreateForLoopback();
		RecordingEmail email = new();
		ServerFactory? started = null;

		ServiceHost service = await ServiceHost.StartAsync(
			database,
			settings =>
			{
				signIn.Configure(settings);
				settings["OpsRotaPlus:Api:PublicBaseAddress"] = "https://oncall.example.test";
			},
			services =>
			{
				signIn.Configure(services);
				services.AddSingleton<IOpsRotaPlusEmailNotificationService>(email);
				services.ConfigureHttpClientDefaults(http => http.ConfigurePrimaryHttpMessageHandler(
					() => Loopback(() => started!.ClientOptions.BaseAddress, certificate)));
			},
			// The development environment is the one that serves the static assets of a build.
			"Development",
			factory =>
			{
				started = factory;
				factory.UseKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(certificate)));
			}).ConfigureAwait(false);

		return new BrowsedHost(signIn, certificate, service, email);
	}

	// A client of a sender of alerts, which trusts the certificate of the test.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client disposes its handler.")]
	public HttpClient Client() => new(Loopback(() => Address, _certificate), disposeHandler: true) { BaseAddress = new Uri($"https://{API_HOST}") };

	public async ValueTask DisposeAsync()
	{
		await Service.Factory.DisposeAsync().ConfigureAwait(false);
		await _signIn.DisposeAsync().ConfigureAwait(false);
		_certificate.Dispose();
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client or the factory of clients disposes it.")]
	private static SocketsHttpHandler Loopback(Func<Uri> address, X509Certificate2 certificate) => new()
	{
		ConnectCallback = async (context, cancellationToken) =>
		{
			int port = context.DnsEndPoint.Host == API_HOST ? address().Port : context.DnsEndPoint.Port;
			string host = context.DnsEndPoint.Host == API_HOST ? IPAddress.Loopback.ToString() : context.DnsEndPoint.Host;
			Socket socket = new(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
			await socket.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);

			return new NetworkStream(socket, ownsSocket: true);
		},
		SslOptions = new SslClientAuthenticationOptions
		{
			// Only the certificate of the test, which no authority has signed.
			RemoteCertificateValidationCallback = (_, presented, _, errors) =>
				errors == SslPolicyErrors.None || presented?.GetCertHashString() == certificate.GetCertHashString(),
		},
	};
}
