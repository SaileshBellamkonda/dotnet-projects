// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

using Grpc.Net.Client;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.NetTiller.Protocol.Gnmi.Loopback;

/// <summary>
/// What a loopback device asks of its client.
/// </summary>
internal sealed record GnmiLoopbackOptions
{
	/// <summary>Gets a value indicating whether the handshake fails unless the client presents <see cref="LoopbackCertificates.Client"/>.</summary>
	public bool RequireClientCertificate { get; init; }
}

/// <summary>
/// A gNMI and gNOI device in process: HTTP/2 over TLS on a free port of 127.0.0.1, with a certificate of its own, a script for its replies and a record of what reaches it.
/// </summary>
internal sealed class GnmiLoopbackServer : IAsyncDisposable
{
	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(15);

	private readonly WebApplication _host;

	private int _disposed;

	private GnmiLoopbackServer(GnmiLoopbackOptions options)
	{
		Gnmi = new ScriptedGnmiService(Replies);
		_host = Build(options);
	}

	/// <summary>Gets the certificate of the device and the one of its client.</summary>
	public LoopbackCertificates Certificates { get; } = new();

	/// <summary>Gets what reached the device.</summary>
	public CallRecorder Recorder { get; } = new();

	/// <summary>Gets the script of the device.</summary>
	public ReplyScript Replies { get; } = new();

	/// <summary>Gets the gNMI service, with the values the device holds.</summary>
	public ScriptedGnmiService Gnmi { get; }

	/// <summary>Gets the port the device listens on.</summary>
	public int Port { get; private set; }

	/// <summary>Gets the address of the device.</summary>
	public Uri Address => new($"https://127.0.0.1:{Port}");

	/// <summary>Starts a device.</summary>
	/// <param name="options">What the device asks of its client.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>The listening device.</returns>
	public static async Task<GnmiLoopbackServer> StartAsync(GnmiLoopbackOptions? options = null, CancellationToken cancellationToken = default)
	{
		GnmiLoopbackServer server = new(options ?? new GnmiLoopbackOptions());
		try
		{
			await server._host.StartAsync(cancellationToken).ConfigureAwait(false);
			server.Port = new Uri(server._host.Urls.Single()).Port;
			return server;
		}
		catch
		{
			await server.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	/// <summary>Makes a channel of the raw gRPC client that accepts one certificate of the device and no other.</summary>
	/// <param name="client">The certificate the client presents, or <see langword="null"/> for none.</param>
	/// <param name="trusted">The certificate the client accepts; the one of this device when <see langword="null"/>.</param>
	/// <returns>The channel; disposing it closes its connections.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The channel disposes the handler.")]
	public GrpcChannel CreateChannel(X509Certificate2? client = null, X509Certificate2? trusted = null)
	{
		byte[] accepted = (trusted ?? Certificates.Server).RawData;
		SocketsHttpHandler handler = new()
		{
			UseProxy = false,
			SslOptions = new SslClientAuthenticationOptions
			{
				RemoteCertificateValidationCallback = (_, certificate, _, _) => certificate is not null && certificate.GetRawCertData().AsSpan().SequenceEqual(accepted),
				LocalCertificateSelectionCallback = client is null ? null : (_, _, _, _, _) => client,
			},
		};

		return GrpcChannel.ForAddress(Address, new GrpcChannelOptions { HttpHandler = handler, DisposeHttpClient = true });
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) == 0)
		{
			// Kestrel aborts what is still in flight when the token ends the wait.
			using CancellationTokenSource limit = new(TimeSpan.FromSeconds(1));
			await _host.StopAsync(limit.Token).WaitAsync(_bound).ConfigureAwait(false);
			await _host.DisposeAsync().ConfigureAwait(false);
			Certificates.Dispose();
		}
	}

	// A frame of gRPC is a flag octet, the length in four octets and the message.
	private static async Task WriteRawReplyAsync(HttpContext context, ReadOnlyMemory<byte> message)
	{
		await context.Request.Body.CopyToAsync(Stream.Null, context.RequestAborted).ConfigureAwait(false);
		context.Response.ContentType = "application/grpc";

		byte[] frame = new byte[5 + message.Length];
		BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(1), message.Length);
		message.CopyTo(frame.AsMemory(5));
		await context.Response.Body.WriteAsync(frame, context.RequestAborted).ConfigureAwait(false);
		context.Response.AppendTrailer("grpc-status", "0");
	}

	private WebApplication Build(GnmiLoopbackOptions options)
	{
		WebApplicationBuilder builder = WebApplication.CreateEmptyBuilder(new());
		_ = builder.WebHost.UseKestrelCore().ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen =>
		{
			listen.Protocols = HttpProtocols.Http2;
			_ = listen.Use(next => connection =>
			{
				Recorder.Connected();
				return next(connection);
			});
			_ = listen.UseHttps(https =>
			{
				https.ServerCertificate = Certificates.Server;
				https.ClientCertificateMode = options.RequireClientCertificate ? ClientCertificateMode.RequireCertificate : ClientCertificateMode.NoCertificate;
				https.ClientCertificateValidation = (certificate, _, _) => certificate.RawData.AsSpan().SequenceEqual(Certificates.Client.RawData);
			});
		}));

		_ = builder.Services.AddRouting();
		_ = builder.Services.AddGrpc(grpc => grpc.Interceptors.Add<RecordingInterceptor>(Recorder));
		_ = builder.Services
			.AddSingleton(Gnmi)
			.AddSingleton(new ScriptedSystemService(Replies))
			.AddSingleton(new ScriptedFileService(Replies))
			.AddSingleton(new ScriptedOsService(Replies))
			.AddSingleton(new ScriptedFactoryResetService(Replies));

		WebApplication host = builder.Build();
		_ = host.Use(async (context, next) =>
		{
			Recorder.Called(new RecordedCall(
				context.Request.Path.Value!,
				[.. context.Request.Headers.Select(static header => new KeyValuePair<string, string>(header.Key, header.Value.ToString()))],
				context.Connection.ClientCertificate?.Thumbprint));

			if (Replies.TryTakeRaw(context.Request.Path.Value!, out ReadOnlyMemory<byte> raw))
			{
				await WriteRawReplyAsync(context, raw).ConfigureAwait(false);
				return;
			}

			await next(context).ConfigureAwait(false);
		});

		_ = host.MapGrpcService<ScriptedGnmiService>();
		_ = host.MapGrpcService<ScriptedSystemService>();
		_ = host.MapGrpcService<ScriptedFileService>();
		_ = host.MapGrpcService<ScriptedOsService>();
		_ = host.MapGrpcService<ScriptedFactoryResetService>();

		return host;
	}
}
