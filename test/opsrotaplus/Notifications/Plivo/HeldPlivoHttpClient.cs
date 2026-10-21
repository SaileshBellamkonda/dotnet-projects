// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Plivo.Client;
using Plivo.Http;

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// An HTTP client for the Plivo SDK that counts the requests and answers none of them until <see cref="Release"/> fails them.
/// </summary>
internal sealed class HeldPlivoHttpClient : IHttpClient
{
	private readonly TaskCompletionSource _released = new();

	/// <summary>Gets the number of requests the SDK made.</summary>
	/// <value>The request count.</value>
	public int Requests { get; private set; }

	/// <summary>Fails the requests held so far and every later one.</summary>
	public void Release() => _released.TrySetException(new InvalidOperationException("Plivo is not reachable in a test."));

	/// <inheritdoc/>
	public async Task<PlivoResponse<T>> SendRequest<T>(string method, string uri, Dictionary<string, object> data, Dictionary<string, string> filesToUpload)
		where T : new()
	{
		Requests++;
		await _released.Task.ConfigureAwait(false);
		return null!;
	}

	/// <inheritdoc/>
	public string AsQueryString(IEnumerable<KeyValuePair<string, object>> data) => string.Empty;
}
