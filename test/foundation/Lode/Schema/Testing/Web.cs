// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Lode.Schema.Testing;

/// <summary>
/// Builds address resolvers that open no connection.
/// </summary>
internal static class Web
{
	/// <summary>The host that the tests allow.</summary>
	public const string HOST = "schemas.example.com";

	/// <summary>A public address, which no test connects to.</summary>
	public const string PUBLIC = "93.184.215.14";

	/// <summary>Makes a resolver whose requests are answered by a handler.</summary>
	/// <param name="handler">The handler.</param>
	/// <param name="hosts">The allowed hosts; the usual one without any.</param>
	/// <param name="loopbackHttp">Whether plain http to a loopback address is on.</param>
	/// <returns>The resolver.</returns>
	public static HttpSchemaResolver Resolver(FakeHandler handler, string[]? hosts = null, bool loopbackHttp = false)
		=> new(Options(hosts ?? [HOST], static (_, _) => ValueTask.FromResult(new[] { IPAddress.Parse(PUBLIC) }), loopbackHttp), handler, null);

	/// <summary>Makes options.</summary>
	/// <param name="hosts">The allowed hosts.</param>
	/// <param name="lookup">The name lookup.</param>
	/// <param name="loopbackHttp">Whether plain http to a loopback address is on.</param>
	/// <returns>The options.</returns>
	public static HttpSchemaResolverOptions Options(
		string[] hosts,
		Func<string, CancellationToken, ValueTask<IPAddress[]>> lookup,
		bool loopbackHttp = false)
	{
		HttpSchemaResolverOptions options = new() { ResolveHost = lookup, AllowLoopbackHttp = loopbackHttp };
		foreach (string host in hosts)
		{
			options.AllowedHosts.Add(host);
		}

		return options;
	}

	/// <summary>Asks a resolver for a reference.</summary>
	/// <param name="resolver">The resolver.</param>
	/// <param name="reference">The reference.</param>
	/// <param name="source">The source of the document, or null.</param>
	/// <param name="maxBytes">The size limit.</param>
	/// <returns>The answer.</returns>
	public static async Task<LodeSchemaResolveResult> AskAsync(HttpSchemaResolver resolver, string reference, string? source = null, int maxBytes = 1024)
		=> await resolver.ResolveAsync(reference, source, maxBytes, TestContext.Current.CancellationToken).ConfigureAwait(true);
}
