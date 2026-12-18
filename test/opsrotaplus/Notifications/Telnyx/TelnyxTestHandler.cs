// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text;

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Answers the Telnyx SDK, which takes one handler for the whole process: a send to <see cref="ACCEPTED_NUMBER"/> is
/// accepted, every other send is refused, and a call leg is alive unless its identifier says <c>dead</c>.
/// </summary>
internal sealed class TelnyxTestHandler : HttpMessageHandler
{
	/// <summary>The one number a send is accepted for.</summary>
	public const string ACCEPTED_NUMBER = "+15550000001";

	private static readonly TelnyxTestHandler _instance = new();

	/// <summary>Gives the SDK this handler; every test class that reaches Telnyx calls it before its first request.</summary>
	public static void Install() => TelnyxConfiguration.HttpMessageHandler = _instance;

	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		string path = request.RequestUri!.AbsolutePath;

		if (request.Method != HttpMethod.Post)
		{
			string alive = path.Contains("dead", StringComparison.Ordinal) ? "false" : "true";

			return Answer(request, HttpStatusCode.OK, $$$"""{"data":{"call_control_id":"id","is_alive":{{{alive}}},"record_type":"call"}}""");
		}

		string sent = await request.Content!.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

		if (!sent.Contains("15550000001", StringComparison.Ordinal))
		{
			return Answer(request, HttpStatusCode.InternalServerError, """{"errors":[{"code":"10000","title":"Dial refused in a test."}]}""");
		}

		return Answer(request, HttpStatusCode.OK, path.Contains("messages", StringComparison.Ordinal)
			? """{"data":{"id":"11111111-2222-3333-4444-555555555555","record_type":"message"}}"""
			: """{"data":{"call_control_id":"call-1","record_type":"call"}}""");
	}

	private static HttpResponseMessage Answer(HttpRequestMessage request, HttpStatusCode status, string body)
		=> new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json"), RequestMessage = request };
}
