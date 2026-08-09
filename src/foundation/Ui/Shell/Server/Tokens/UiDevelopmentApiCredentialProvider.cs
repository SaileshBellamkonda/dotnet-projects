// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Shell.Server.Tokens;

/// <summary>
/// No credential: the fixed user of development has no token, so the APIs have to accept calls without one.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via dependency injection.")]
internal sealed class UiDevelopmentApiCredentialProvider : IApiCredentialProvider
{
	/// <inheritdoc/>
	public ValueTask<ApiCredentialResult> GetCredentialAsync(UiDownstreamApi api, CancellationToken cancellationToken = default)
		=> ValueTask.FromResult(ApiCredentialResult.None);
}
