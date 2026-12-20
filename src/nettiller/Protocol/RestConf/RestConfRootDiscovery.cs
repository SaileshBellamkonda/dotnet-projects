// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Asks a device for the path of its RESTCONF root resource at <c>/.well-known/host-meta</c> (RFC 8040 section 3.1).
/// </summary>
/// <remarks>
/// A redirect is not followed, although RFC 6415 section 2 asks a client to: it would take the request, and later the credential, to an address that the device chose. The content type of the answer is not judged.
/// </remarks>
internal static class RestConfRootDiscovery
{
	private const string HOST_META = "/.well-known/host-meta";

	/// <summary>Discovers the root.</summary>
	/// <param name="exchange">The connection to the device.</param>
	/// <param name="origin">The scheme, host and port of the device.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the path of the root resource.</returns>
	/// <exception cref="DeviceProtocolException">The device does not answer with a host-meta document that names one root.</exception>
	/// <inheritdoc cref="IRestConfExchange.SendAsync" path="/exception"/>
	internal static async Task<string> DiscoverAsync(IRestConfExchange exchange, string origin, CancellationToken cancellationToken)
	{
		RestConfMessage answer = await exchange.SendAsync(
			new() { Method = HttpMethod.Get, Address = new Uri(origin + HOST_META), Headers = RestConfMessage.HeadersOf(("Accept", "application/xrd+xml")) },
			cancellationToken).ConfigureAwait(false);

		return answer.StatusCode == 200
			? RestConfHostMeta.RootPath(answer.Body)
			: throw new DeviceProtocolException(string.Create(
				CultureInfo.InvariantCulture,
				$"The device answered the discovery of the RESTCONF root with status {answer.StatusCode}; a redirect is not followed. Set RestConfOptions.RootPath."));
	}
}
