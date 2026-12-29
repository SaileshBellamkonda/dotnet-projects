// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Api.Chat;

/// <summary>Sends answers to the response address a Slack interaction brings, and to no other address.</summary>
/// <param name="transport">The handler that sends, which this disposes. The registered one follows no redirect and refuses internal addresses.</param>
/// <remarks>The address lets whoever holds it post to the channel, so it is never logged: the client has no request logging of its own.</remarks>
internal sealed class SlackChatReplyClient(HttpMessageHandler transport) : IDisposable
{
	private const string RESPONSE_HOST = "hooks.slack.com";

	private readonly HttpMessageInvoker _client = new(transport, disposeHandler: true);

	/// <summary>Says whether an address is one Slack gives to answer an interaction.</summary>
	/// <param name="address">The address.</param>
	/// <returns><see langword="true"/> for an HTTPS address on <c>hooks.slack.com</c> at the default port and without credentials.</returns>
	public static bool IsResponseAddress([NotNullWhen(true)] Uri? address)
		=> address is { IsAbsoluteUri: true, IsDefaultPort: true, UserInfo.Length: 0 }
			&& string.Equals(address.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal)
			&& string.Equals(address.Host, RESPONSE_HOST, StringComparison.OrdinalIgnoreCase);

	/// <summary>Sends an answer.</summary>
	/// <param name="address">An address <see cref="IsResponseAddress"/> accepts.</param>
	/// <param name="answer">The answer.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task completing with the status Slack answers with.</returns>
	/// <exception cref="ArgumentException">The address is not one of Slack.</exception>
	public async Task<HttpStatusCode> PostAsync(Uri address, JsonObject answer, CancellationToken cancellationToken = default)
	{
		if (!IsResponseAddress(address))
		{
			throw new ArgumentException("The address is not a Slack response address.", nameof(address));
		}

		ArgumentNullException.ThrowIfNull(answer);

		using HttpRequestMessage request = new(HttpMethod.Post, address)
		{
			Content = new StringContent(answer.ToJsonString(), Encoding.UTF8, "application/json"),
		};
		using HttpResponseMessage response = await _client.SendAsync(request, cancellationToken).ConfigureAwait(false);
		return response.StatusCode;
	}

	/// <inheritdoc/>
	public void Dispose() => _client.Dispose();
}
