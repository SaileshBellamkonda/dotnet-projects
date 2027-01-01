// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

using GoldBull.Ui;

namespace GoldBull.Dashboards.Ui;

/// <summary>The dashboard catalog of a browser: it calls the endpoints of its own host, which act for the signed-in user.</summary>
/// <remarks>Every outcome is a status, as with the catalog in process; an answer that cannot be read is a failure.</remarks>
public sealed class HttpDashboardCatalog : IDashboardCatalog
{
	private readonly HttpClient _client;

	/// <summary>Initializes a new instance of the <see cref="HttpDashboardCatalog"/> class.</summary>
	/// <param name="client">A client whose base address is the application's; the browser adds the sign-in cookie.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="client"/> is <see langword="null"/>.</exception>
	public HttpDashboardCatalog(HttpClient client)
	{
		ArgumentNullException.ThrowIfNull(client);

		_client = client;
	}

	/// <inheritdoc/>
	public Task<DashboardResult<IReadOnlyList<DashboardSummary>>> ListAsync(CancellationToken cancellationToken = default)
		=> ReadAsync(HttpMethod.Get, DashboardEndpointPaths.ROOT, null, DashboardHttpJsonContext.Default.IReadOnlyListDashboardSummary, cancellationToken);

	/// <inheritdoc/>
	public Task<DashboardResult<Dashboard>> GetAsync(Guid id, CancellationToken cancellationToken = default)
		=> ReadAsync(HttpMethod.Get, PathOf(id), null, DashboardHttpJsonContext.Default.Dashboard, cancellationToken);

	/// <inheritdoc/>
	public Task<DashboardResult<Dashboard>> CreateAsync(DashboardDefinition definition, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(definition);

		return ReadAsync(HttpMethod.Post, DashboardEndpointPaths.ROOT, DashboardDefinitionJson.Serialize(definition), DashboardHttpJsonContext.Default.Dashboard, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<DashboardResult<Dashboard>> UpdateAsync(Guid id, long expectedVersion, DashboardDefinition definition, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(definition);

		return ReadAsync(HttpMethod.Put, $"{PathOf(id)}?version={Number(expectedVersion)}", DashboardDefinitionJson.Serialize(definition), DashboardHttpJsonContext.Default.Dashboard, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<DashboardResult<Dashboard>> CopyAsync(Guid id, string title, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(title);

		string body = JsonSerializer.Serialize(new DashboardCopyRequest(title), DashboardHttpJsonContext.Default.DashboardCopyRequest);

		return ReadAsync(HttpMethod.Post, $"{PathOf(id)}/copy", body, DashboardHttpJsonContext.Default.Dashboard, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<DashboardResult> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
		=> WriteAsync(HttpMethod.Delete, PathOf(id), null, cancellationToken);

	/// <inheritdoc/>
	public Task<DashboardResult<IReadOnlyList<DashboardShare>>> GetSharesAsync(Guid id, CancellationToken cancellationToken = default)
		=> ReadAsync(HttpMethod.Get, $"{PathOf(id)}/shares", null, DashboardHttpJsonContext.Default.IReadOnlyListDashboardShare, cancellationToken);

	/// <inheritdoc/>
	public Task<DashboardResult> SetSharesAsync(Guid id, IReadOnlyList<DashboardShare> shares, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(shares);

		return WriteAsync(HttpMethod.Put, $"{PathOf(id)}/shares", JsonSerializer.Serialize(shares, DashboardHttpJsonContext.Default.IReadOnlyListDashboardShare), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<DashboardResult> SetPreferenceAsync(Guid id, DashboardPreference preference, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(preference);

		return WriteAsync(HttpMethod.Put, $"{PathOf(id)}/preference", JsonSerializer.Serialize(preference, DashboardHttpJsonContext.Default.DashboardPreference), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<DashboardResult<IReadOnlyList<DashboardRevision>>> ListRevisionsAsync(Guid id, CancellationToken cancellationToken = default)
		=> ReadAsync(HttpMethod.Get, $"{PathOf(id)}/revisions", null, DashboardHttpJsonContext.Default.IReadOnlyListDashboardRevision, cancellationToken);

	/// <inheritdoc/>
	public Task<DashboardResult<DashboardDefinition>> GetRevisionAsync(Guid id, long version, CancellationToken cancellationToken = default)
		=> ReadAsync(HttpMethod.Get, $"{PathOf(id)}/revisions/{Number(version)}", null, DashboardHttpJsonContext.Default.DashboardDefinition, cancellationToken);

	private static string PathOf(Guid id) => $"{DashboardEndpointPaths.ROOT}/{id:D}";

	private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

	private async Task<DashboardResult<T>> ReadAsync<T>(HttpMethod method, string path, string? body, JsonTypeInfo<T> type, CancellationToken cancellationToken)
		where T : class
	{
		(DashboardStatus status, IReadOnlyList<string> errors, string answer) = await SendAsync(method, path, body, cancellationToken).ConfigureAwait(false);

		if (status != DashboardStatus.Ok)
		{
			return DashboardResult<T>.Failure(status, errors);
		}

		try
		{
			return JsonSerializer.Deserialize(answer, type) is { } value
				? DashboardResult<T>.Ok(value)
				: DashboardResult<T>.Failure(DashboardStatus.Failed);
		}
		catch (JsonException)
		{
			return DashboardResult<T>.Failure(DashboardStatus.Failed);
		}
	}

	private async Task<DashboardResult> WriteAsync(HttpMethod method, string path, string? body, CancellationToken cancellationToken)
	{
		(DashboardStatus status, IReadOnlyList<string> errors, _) = await SendAsync(method, path, body, cancellationToken).ConfigureAwait(false);

		return status == DashboardStatus.Ok ? DashboardResult.Ok() : DashboardResult.Failure(status, errors);
	}

	private async Task<(DashboardStatus Status, IReadOnlyList<string> Errors, string Body)> SendAsync(HttpMethod method, string path, string? body, CancellationToken cancellationToken)
	{
		using HttpRequestMessage request = new(method, new Uri(path, UriKind.Relative));
		request.Headers.Add(UiHostEndpoints.ANTI_FORGERY_HEADER_NAME, UiHostEndpoints.ANTI_FORGERY_HEADER_VALUE);

		if (body is not null)
		{
			request.Content = new StringContent(body, Encoding.UTF8, "application/json");
		}

		try
		{
			using HttpResponseMessage response = await _client.SendAsync(request, cancellationToken).ConfigureAwait(false);
			string answer = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

			return response.StatusCode switch
			{
				HttpStatusCode.OK or HttpStatusCode.NoContent => (DashboardStatus.Ok, [], answer),
				HttpStatusCode.BadRequest => (DashboardStatus.Invalid, ErrorsOf(answer), answer),
				HttpStatusCode.Unauthorized => (DashboardStatus.SignInRequired, [], answer),
				HttpStatusCode.NotFound => (DashboardStatus.NotFound, [], answer),
				HttpStatusCode.Conflict => (DashboardStatus.Conflict, [], answer),
				_ => (DashboardStatus.Failed, [], answer),
			};
		}
		catch (HttpRequestException)
		{
			return (DashboardStatus.Failed, [], string.Empty);
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			// The client's own time limit.
			return (DashboardStatus.Failed, [], string.Empty);
		}
	}

	private static IReadOnlyList<string> ErrorsOf(string answer)
	{
		try
		{
			return JsonSerializer.Deserialize(answer, DashboardHttpJsonContext.Default.DashboardProblem)?.Errors ?? [];
		}
		catch (JsonException)
		{
			return [];
		}
	}
}
