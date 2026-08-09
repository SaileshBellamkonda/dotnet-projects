// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Browser;

/// <summary>
/// The credential of a browser call: the header the forwarder asks for. The host adds the user's token; the browser never
/// holds one.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via dependency injection.")]
internal sealed class UiForwarderCredentialProvider : IApiCredentialProvider
{
	private static readonly ApiCredentialResult _antiForgeryHeader = ApiCredentialResult.FromCredential(
		new ApiCredential(UiHostEndpoints.ANTI_FORGERY_HEADER_NAME, UiHostEndpoints.ANTI_FORGERY_HEADER_VALUE));

	/// <inheritdoc/>
	public ValueTask<ApiCredentialResult> GetCredentialAsync(UiDownstreamApi api, CancellationToken cancellationToken = default)
		=> ValueTask.FromResult(_antiForgeryHeader);
}
