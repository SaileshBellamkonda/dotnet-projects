// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Http.Internal;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>
/// A hand-rolled <see cref="IJsonHttpClient"/> recording the token each call receives. Only the methods
/// <see cref="JsonHttpSteps"/> calls are implemented: those without a body and those with a <see cref="JsonNode"/> one. The generic methods are unused here.
/// </summary>
internal sealed class FakeJsonHttpClient : IJsonHttpClient
{
	public Func<CancellationToken, Task<HttpResponseMessage>>? Respond { get; set; }

	public List<CancellationToken> ObservedTokens { get; } = [];

	public Task<HttpResponseMessage> GetAsync(string path, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default)
		=> Invoke(cancellationToken);

	public Task<HttpResponseMessage> GetAsync(string path, JsonNode body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default)
		=> Invoke(cancellationToken);

	public Task<HttpResponseMessage> PostAsync(string path, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default)
		=> Invoke(cancellationToken);

	public Task<HttpResponseMessage> PostAsync(string path, JsonNode body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default)
		=> Invoke(cancellationToken);

	public Task<HttpResponseMessage> PutAsync(string path, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default)
		=> Invoke(cancellationToken);

	public Task<HttpResponseMessage> PutAsync(string path, JsonNode body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default)
		=> Invoke(cancellationToken);

	public Task<HttpResponseMessage> PatchAsync(string path, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default)
		=> Invoke(cancellationToken);

	public Task<HttpResponseMessage> PatchAsync(string path, JsonNode body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default)
		=> Invoke(cancellationToken);

	public Task<HttpResponseMessage> DeleteAsync(string path, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default)
		=> Invoke(cancellationToken);

	public Task<HttpResponseMessage> DeleteAsync(string path, JsonNode body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default)
		=> Invoke(cancellationToken);

	public Task<ApiResponse<TResp>> GetAsync<TResp>(string path, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TResp : class => throw new NotSupportedException();
	public Task<ApiResponse<TResp>> GetAsync<TReq, TResp>(string path, TReq body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TReq : class where TResp : class => throw new NotSupportedException();
	public Task<HttpResponseMessage> GetAsync<TReq>(string path, TReq body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TReq : class => throw new NotSupportedException();
	public Task<ApiResponse<TResp>> PostAsync<TResp>(string path, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TResp : class => throw new NotSupportedException();
	public Task<ApiResponse<TResp>> PostAsync<TReq, TResp>(string path, TReq body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TReq : class where TResp : class => throw new NotSupportedException();
	public Task<HttpResponseMessage> PostAsync<TReq>(string path, TReq body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TReq : class => throw new NotSupportedException();
	public Task<ApiResponse<TResp>> PutAsync<TResp>(string path, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TResp : class => throw new NotSupportedException();
	public Task<ApiResponse<TResp>> PutAsync<TReq, TResp>(string path, TReq body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TReq : class where TResp : class => throw new NotSupportedException();
	public Task<HttpResponseMessage> PutAsync<TReq>(string path, TReq body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TReq : class => throw new NotSupportedException();
	public Task<ApiResponse<TResp>> PatchAsync<TResp>(string path, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TResp : class => throw new NotSupportedException();
	public Task<ApiResponse<TResp>> PatchAsync<TReq, TResp>(string path, TReq body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TReq : class where TResp : class => throw new NotSupportedException();
	public Task<HttpResponseMessage> PatchAsync<TReq>(string path, TReq body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TReq : class => throw new NotSupportedException();
	public Task<ApiResponse<TResp>> DeleteAsync<TResp>(string path, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TResp : class => throw new NotSupportedException();
	public Task<ApiResponse<TResp>> DeleteAsync<TReq, TResp>(string path, TReq body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TReq : class where TResp : class => throw new NotSupportedException();
	public Task<HttpResponseMessage> DeleteAsync<TReq>(string path, TReq body, IDictionary<string, string>? query = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) where TReq : class => throw new NotSupportedException();

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Ownership passes to the caller, which disposes it via the using in JsonHttpSteps.ExecuteAsync.")]
	private Task<HttpResponseMessage> Invoke(CancellationToken cancellationToken)
	{
		ObservedTokens.Add(cancellationToken);
		return Respond?.Invoke(cancellationToken) ?? Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
	}
}
