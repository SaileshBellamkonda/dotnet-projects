// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using Amazon.Runtime;

using GoldBull.Connections.Aws.Internal;

namespace GoldBull.Connections.Aws;

/// <summary>
/// The worked examples of the AWS documentation "Signature calculations for the authorization header: transferring the payload in a single chunk"
/// (Amazon S3 API reference), with its example keys, time, region and bucket. They cover the order of the query, an encoded path and the hash of a body.
/// The session token is checked against <see cref="SignatureVerifier"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AwsSignatureVectorTests
{
	private const string ACCESS_KEY = "AKIAIOSFODNN7EXAMPLE";

	private const string SECRET_KEY = "wJalrXUtnFEMI/K7MDENG/bPxRfiCYEXAMPLEKEY";

	private static readonly DateTimeOffset s_time = new(2013, 5, 24, 0, 0, 0, TimeSpan.Zero);

	[Theory]
	[InlineData("GET", "test.txt", "Range=bytes=0-9", null, "f0e8bdb87c964420e857bd35b5d6ed310bd44f0170aba48dd91039c6036bdb41")]
	[InlineData("PUT", "test%24file.text", "Date=Fri, 24 May 2013 00:00:00 GMT;x-amz-storage-class=REDUCED_REDUNDANCY", "Welcome to Amazon S3.",
		"98ad721746da40c64f1a55b78f14c238d841ea1380cd77a1b5971af0ece108bd")]
	[InlineData("GET", "?lifecycle", "", null, "fea454ca298b7da1c68078a5d1bdbfbbe0d65c699e0f91ac7a200a0136783543")]
	[InlineData("GET", "?prefix=J&max-keys=2", "", null, "34b48302e7b5fa45bde8084f4b7868a86f0a534bc59db6670ed5711ef69dc6f7")]
	public async Task SignAsync_GivesTheSignatureOfTheDocumentation(string method, string target, string headers, string? body, string signature)
	{
		ArgumentNullException.ThrowIfNull(method);
		ArgumentNullException.ThrowIfNull(headers);

		Dictionary<string, string> covered = headers.Split(';', StringSplitOptions.RemoveEmptyEntries)
			.Select(static header => header.Split('=', 2))
			.ToDictionary(static parts => parts[0], static parts => parts[1]);

		IReadOnlyDictionary<string, string> signed = await AwsRequestSigner.SignAsync(
			new HttpMethod(method),
			new Uri("https://examplebucket.s3.amazonaws.com/" + target),
			covered,
			body is null ? null : Encoding.UTF8.GetBytes(body),
			new BasicAWSCredentials(ACCESS_KEY, SECRET_KEY),
			"us-east-1",
			"s3",
			s_time,
			TestContext.Current.CancellationToken);

		string authorization = signed["Authorization"];
		Assert.StartsWith("AWS4-HMAC-SHA256 Credential=" + ACCESS_KEY + "/20130524/us-east-1/s3/aws4_request", authorization, StringComparison.Ordinal);
		Assert.EndsWith("Signature=" + signature, authorization, StringComparison.Ordinal);
		Assert.Equal("20130524T000000Z", signed["X-Amz-Date"]);
	}

	[Fact]
	public async Task SignAsync_WithSessionCredentials_SignsTheToken()
	{
		Uri address = new("https://abc.execute-api.us-east-1.amazonaws.com/prod/a%20b?z=2&a=1");

		IReadOnlyDictionary<string, string> signed = await AwsRequestSigner.SignAsync(
			HttpMethod.Get, address, new Dictionary<string, string>(), null, new SessionAWSCredentials(ACCESS_KEY, SECRET_KEY, "the-session-token"),
			"us-east-1", "execute-api", s_time, TestContext.Current.CancellationToken);

		string request = "GET /prod/a%20b?z=2&a=1 HTTP/1.1\r\nHost: " + address.Authority + "\r\n"
			+ string.Concat(signed.Select(static header => header.Key + ": " + header.Value + "\r\n")) + "\r\n";
		Assert.True(SignatureVerifier.Verifies(request, SECRET_KEY, "the-session-token"));
		Assert.False(SignatureVerifier.Verifies(request, "another-secret", "the-session-token"));
	}
}
