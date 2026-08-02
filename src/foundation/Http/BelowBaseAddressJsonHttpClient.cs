// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Http;

/// <summary>
/// Passes every call to the Refit client with the leading <c>/</c> characters of the path removed.
/// </summary>
/// <param name="inner">The client Refit generated.</param>
/// <remarks>
/// <para>
/// The routes of <see cref="IJsonHttpClient"/> add the slash themselves. A second one would make the address of the request protocol-relative
/// when the base address has no path, and the first segment of the path would be taken as the host.
/// </para>
/// </remarks>
internal sealed class BelowBaseAddressJsonHttpClient(IJsonHttpClient inner) : IJsonHttpClient
{
	/// <inheritdoc/>
	public Task<ApiResponse<TResp>> GetAsync<TResp>(string path,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TResp : class
		=> inner.GetAsync<TResp>(BelowBaseAddress(path), query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> GetAsync(string path,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		=> inner.GetAsync(BelowBaseAddress(path), query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<ApiResponse<TResp>> GetAsync<TReq, TResp>(string path,
		TReq body,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		where TResp : class
		=> inner.GetAsync<TReq, TResp>(BelowBaseAddress(path), body, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> GetAsync<TReq>(string path,
		TReq body,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		=> inner.GetAsync<TReq>(BelowBaseAddress(path), body, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> GetAsync(string path,
		JsonNode body,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		=> inner.GetAsync(BelowBaseAddress(path), body, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<ApiResponse<TResp>> PostAsync<TResp>(string path,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TResp : class
		=> inner.PostAsync<TResp>(BelowBaseAddress(path), query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> PostAsync(string path,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		=> inner.PostAsync(BelowBaseAddress(path), query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<ApiResponse<TResp>> PostAsync<TReq, TResp>(string path,
		TReq body,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		where TResp : class
		=> inner.PostAsync<TReq, TResp>(BelowBaseAddress(path), body, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> PostAsync<TReq>(string path,
		TReq body,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		=> inner.PostAsync<TReq>(BelowBaseAddress(path), body, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> PostAsync(string path,
		JsonNode body,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		=> inner.PostAsync(BelowBaseAddress(path), body, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<ApiResponse<TResp>> PutAsync<TResp>(string path,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TResp : class
		=> inner.PutAsync<TResp>(BelowBaseAddress(path), query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> PutAsync(string path,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		=> inner.PutAsync(BelowBaseAddress(path), query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<ApiResponse<TResp>> PutAsync<TReq, TResp>(string path,
		TReq body,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		where TResp : class
		=> inner.PutAsync<TReq, TResp>(BelowBaseAddress(path), body, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> PutAsync<TReq>(string path,
		TReq body,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		=> inner.PutAsync<TReq>(BelowBaseAddress(path), body, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> PutAsync(string path,
		JsonNode body,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		=> inner.PutAsync(BelowBaseAddress(path), body, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<ApiResponse<TResp>> PatchAsync<TResp>(string path,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TResp : class
		=> inner.PatchAsync<TResp>(BelowBaseAddress(path), query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> PatchAsync(string path,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		=> inner.PatchAsync(BelowBaseAddress(path), query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<ApiResponse<TResp>> PatchAsync<TReq, TResp>(string path,
		TReq body,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		where TResp : class
		=> inner.PatchAsync<TReq, TResp>(BelowBaseAddress(path), body, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> PatchAsync<TReq>(string path,
		TReq body,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		=> inner.PatchAsync<TReq>(BelowBaseAddress(path), body, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> PatchAsync(string path,
		JsonNode body,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		=> inner.PatchAsync(BelowBaseAddress(path), body, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<ApiResponse<TResp>> DeleteAsync<TResp>(string path,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TResp : class
		=> inner.DeleteAsync<TResp>(BelowBaseAddress(path), query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> DeleteAsync(string path,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		=> inner.DeleteAsync(BelowBaseAddress(path), query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<ApiResponse<TResp>> DeleteAsync<TReq, TResp>(string path,
		TReq body,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		where TResp : class
		=> inner.DeleteAsync<TReq, TResp>(BelowBaseAddress(path), body, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> DeleteAsync<TReq>(string path,
		TReq body,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		=> inner.DeleteAsync<TReq>(BelowBaseAddress(path), body, query, headers, cancellationToken);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> DeleteAsync(string path,
		JsonNode body,
		IDictionary<string, string>? query = null,
		IDictionary<string, string>? headers = null,
		CancellationToken cancellationToken = default)
		=> inner.DeleteAsync(BelowBaseAddress(path), body, query, headers, cancellationToken);

	private static string BelowBaseAddress(string path)
		=> path is ['/', ..] ? path.TrimStart('/') : path;
}
