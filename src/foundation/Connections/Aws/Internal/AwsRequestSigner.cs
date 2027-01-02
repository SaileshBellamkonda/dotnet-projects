// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Amazon;
using Amazon.Runtime;
using Amazon.Runtime.Signing;

namespace GoldBull.Connections.Aws.Internal;

/// <summary>Signs one request with AWS Signature Version 4, through the signer of the AWS SDK.</summary>
internal static class AwsRequestSigner
{
	/// <summary>Signs a request.</summary>
	/// <param name="method">The method.</param>
	/// <param name="address">The absolute address as it is sent.</param>
	/// <param name="headers">The headers that the signature covers besides those the signer adds.</param>
	/// <param name="body">The body as it is sent, or <see langword="null"/> without one.</param>
	/// <param name="credentials">The keys.</param>
	/// <param name="region">The region.</param>
	/// <param name="service">The signing name of the service.</param>
	/// <param name="time">The time of the signature.</param>
	/// <param name="cancellationToken">A token that cancels the work.</param>
	/// <returns>The headers to put on the request.</returns>
	public static async Task<IReadOnlyDictionary<string, string>> SignAsync(
		HttpMethod method, Uri address, IReadOnlyDictionary<string, string> headers, byte[]? body, AWSCredentials credentials, string region, string service,
		DateTimeOffset time, CancellationToken cancellationToken)
	{
		AWSSigningRequest request = new() { HttpMethod = method, RequestUri = address, Content = body };
		foreach (KeyValuePair<string, string> header in headers)
		{
			request.Headers[header.Key] = header.Value;
		}

		AWSSigV4Parameters parameters = new() { Credentials = credentials, Region = RegionEndpoint.GetBySystemName(region), Service = service, SignedAt = time.UtcDateTime };
		AWSSigningResult result = await AWSSigV4Signer.SignAsync(request, parameters, cancellationToken).ConfigureAwait(false);
		return new Dictionary<string, string>(result.Headers, StringComparer.OrdinalIgnoreCase);
	}
}
