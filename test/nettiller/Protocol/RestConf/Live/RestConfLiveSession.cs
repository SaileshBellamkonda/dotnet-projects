// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Testing;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Protocol.RestConf.Live;

/// <summary>A RESTCONF client of one test, registered as a host registers it, that pins the certificate of the target and records its audit trail, transcript and log.</summary>
internal sealed class RestConfLiveSession : IAsyncDisposable
{
	private readonly ServiceProvider _provider;

	/// <summary>Initializes a new instance of the <see cref="RestConfLiveSession"/> class.</summary>
	/// <param name="node">The started target.</param>
	/// <param name="allowHttp2">Whether the client asks for HTTP/2; the default of the options is HTTP/1.1.</param>
	internal RestConfLiveSession(RestConfLiveNode node, bool allowHttp2 = false)
	{
		Sinks = new RecordingSinks();
		ServiceCollection services = new();
		_ = services.AddSingleton(Sinks.Audit);
		_ = services.AddSingleton(Sinks.Transcripts);
		_ = services.AddLogging(logging => logging.AddProvider(Sinks.Logging).SetMinimumLevel(LogLevel.Trace));
		_ = services.AddNetTiller(static options => options.DeviceType = "endpoint_only")
			.UseRestConfProtocol(options =>
			{
				options.RootPath = node.RootPath;
				options.AllowHttp2 = allowHttp2;
				options.AuthenticationMode = node.Mode;
				options.Tls.TrustMode = RestConfTrustMode.PinnedOnly;
				options.Tls.ServerCertificatePins.Add(node.ServerPin);
			});
		_provider = services.BuildServiceProvider();
		Client = _provider.GetRequiredService<IRestConfClient>();
	}

	/// <summary>Gets the client.</summary>
	/// <value>The client of the registration.</value>
	internal IRestConfClient Client { get; }

	/// <summary>Gets what was recorded.</summary>
	/// <value>The sinks of this session.</value>
	internal RecordingSinks Sinks { get; }

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await _provider.DisposeAsync();
		Sinks.Dispose();
	}
}
