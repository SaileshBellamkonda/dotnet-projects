// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Clients;

/// <summary>
/// Attaches the credential of one scope to the requests of that scope's client of one API.
/// </summary>
/// <param name="api">The API the client calls.</param>
/// <param name="credentials">The credential provider of the scope.</param>
/// <param name="session">Told when a call is refused for want of a sign-in, or <see langword="null"/> when nothing listens.</param>
/// <remarks>
/// Never registered with the dependency injection container, because a handler that the HTTP client factory creates
/// would resolve the provider from the factory's scope instead of the caller's.
/// </remarks>
internal sealed class ApiCredentialHandler(UiDownstreamApi api, IApiCredentialProvider credentials, UiSessionState? session) : DelegatingHandler
{
	/// <summary>
	/// Gets or sets the address below which requests receive the credential; without one, no request does.
	/// </summary>
	/// <value>An absolute address that ends with a slash, or <see langword="null"/>.</value>
	public Uri? BaseAddress { get; set; }

	/// <inheritdoc/>
	protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
		=> throw new NotSupportedException("A client of a UI API sends requests asynchronously only.");

	/// <inheritdoc/>
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		bool belowBaseAddress = IsBelowBaseAddress(request.RequestUri);

		if (belowBaseAddress)
		{
			ApiCredentialResult result;

			try
			{
				result = await credentials.GetCredentialAsync(api, cancellationToken).ConfigureAwait(false);
			}
			catch (TimeoutException exception)
			{
				// The credential could not be obtained in time, which is a failed call like any other that did not reach the API.
				throw new HttpRequestException(
					$"No credential for the API '{api.Name}' was obtained in time.",
					exception,
					HttpStatusCode.ServiceUnavailable);
			}

			if (result.SignInRequired)
			{
				session?.ReportSignInRequired();
				return new HttpResponseMessage(HttpStatusCode.Unauthorized) { RequestMessage = request };
			}

			if (result.Credential is { } credential)
			{
				request.Headers.Remove(credential.HeaderName);

				if (!request.Headers.TryAddWithoutValidation(credential.HeaderName, credential.HeaderValue))
				{
					throw new InvalidOperationException($"'{credential.HeaderName}' cannot be sent as a request header.");
				}
			}
		}

		HttpResponseMessage response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);

		// The API, or a forwarder in front of it, no longer accepts the user.
		if (belowBaseAddress && response.StatusCode == HttpStatusCode.Unauthorized)
		{
			session?.ReportSignInRequired();
		}

		return response;
	}

	private bool IsBelowBaseAddress(Uri? target)
		=> BaseAddress is { } baseAddress
			&& target is { IsAbsoluteUri: true }
			&& Uri.Compare(baseAddress, target, UriComponents.SchemeAndServer, UriFormat.UriEscaped, StringComparison.OrdinalIgnoreCase) == 0
			&& target.AbsolutePath.StartsWith(baseAddress.AbsolutePath, StringComparison.Ordinal);
}
