// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.Ui.Shell.Server.Forwarding;

/// <summary>
/// The HTTP pipeline of the forwarder: it follows no redirect, keeps no cookie and decompresses nothing, so that every
/// response reaches the browser as the API sent it.
/// </summary>
/// <remarks>
/// The forwarder owns one handler of its own. It does not use the primary handler or the delegating handlers of the named
/// <see cref="HttpClient"/> that registers the API for the host's own calls, so a client certificate, a custom certificate
/// authority, a proxy or a resilience handler set on that client does not apply to a call through the forwarder. An API that
/// can be reached only with such a setting works from the server and fails through the forwarder's address.
/// </remarks>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via dependency injection.")]
internal sealed class UiForwarderInvoker : IDisposable
{
	/// <summary>Creates the pipeline.</summary>
	/// <param name="options">The options of the server half, for the headers a host adds.</param>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The invoker owns the handler and disposes it.")]
	public UiForwarderInvoker(IOptions<UiShellServerOptions> options)
	{
		ArgumentNullException.ThrowIfNull(options);

		SocketsHttpHandler handler = new()
		{
			AllowAutoRedirect = false,
			AutomaticDecompression = DecompressionMethods.None,
			UseCookies = false,
			EnableMultipleHttp2Connections = true,
			ConnectTimeout = TimeSpan.FromSeconds(15),
			PooledConnectionLifetime = TimeSpan.FromMinutes(2),
			// This is where the trace of the host is written into a call, after the headers were chosen.
			ActivityHeadersPropagator = options.Value.ForwarderAdditionalRequestHeaders.Contains("baggage")
				? DistributedContextPropagator.Current
				: new UiForwarderPropagator(DistributedContextPropagator.Current),
		};

		Invoker = new HttpMessageInvoker(handler, disposeHandler: true);
	}

	/// <summary>Gets the pipeline that <c>IHttpForwarder</c> sends with.</summary>
	public HttpMessageInvoker Invoker { get; }

	/// <inheritdoc/>
	public void Dispose() => Invoker.Dispose();
}
