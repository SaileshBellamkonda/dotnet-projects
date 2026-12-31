// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json;

using GoldBull.LogMgmt.Ui.Components;

using Microsoft.AspNetCore.Components;

namespace GoldBull.LogMgmt.Ui.Pages;

/// <summary>
/// The log search. The filters are kept in the address, apart from the search text and the properties, which can hold
/// what should not stay in a browser history or an access log.
/// </summary>
public sealed partial class LogSearch : IDisposable
{
	private const string ANY_LEVEL = "Any";

	// The page size of the API: a page with fewer entries and a cursor has not searched the range to its end.
	private const int PAGE_SIZE = 100;

	private static readonly string[] s_levels = [ANY_LEVEL, "Trace", "Debug", "Information", "Warning", "Error", "Critical"];

	private readonly LogSearchForm _form = new();

	private readonly List<LogEntryResponse> _entries = [];

	private LogSearchRequest? _request;

	private string? _cursor;

	private bool _busy;

	private bool _answered;

	private ViewStateKind? _failure;

	private string? _failureMessage;

	private string? _invalid;

	private CancellationTokenSource? _running;

	/// <summary>Gets or sets the start of the range in the address.</summary>
	[Parameter]
	[SupplyParameterFromQuery(Name = "from")]
	public string? From { get; set; }

	/// <summary>Gets or sets the end of the range in the address.</summary>
	[Parameter]
	[SupplyParameterFromQuery(Name = "to")]
	public string? To { get; set; }

	/// <summary>Gets or sets the application ids in the address.</summary>
	[Parameter]
	[SupplyParameterFromQuery(Name = "app")]
	public string? Applications { get; set; }

	/// <summary>Gets or sets the lowest level in the address.</summary>
	[Parameter]
	[SupplyParameterFromQuery(Name = "level")]
	public string? Level { get; set; }

	/// <summary>Gets or sets the trace id in the address.</summary>
	[Parameter]
	[SupplyParameterFromQuery(Name = "trace")]
	public string? Trace { get; set; }

	[Inject]
	private ILogSearchApiClient Client { get; set; } = default!;

	[Inject]
	private NavigationManager Navigation { get; set; } = default!;

	[Inject]
	private TimeProvider Clock { get; set; } = default!;

	/// <inheritdoc/>
	public void Dispose()
	{
		_running?.Cancel();
		_running?.Dispose();
		_running = null;
	}

	/// <inheritdoc/>
	protected override void OnInitialized()
	{
		_form.SetLastDay(Clock.GetUtcNow());
		_form.From = From ?? _form.From;
		_form.To = To ?? _form.To;
		_form.Applications = Applications ?? string.Empty;
		_form.Level = Level is not null && s_levels.Contains(Level) && Level != ANY_LEVEL ? Level : string.Empty;
		_form.Trace = Trace ?? string.Empty;
	}

	/// <inheritdoc/>
	protected override async Task OnAfterRenderAsync(bool firstRender)
	{
		// Not before the page is interactive: every search is audited, and prerendering would search once more.
		if (firstRender)
		{
			await SearchAsync(keepInAddress: false).ConfigureAwait(true);
			StateHasChanged();
		}
	}

	private Task SubmitAsync() => SearchAsync(keepInAddress: true);

	private async Task SearchAsync(bool keepInAddress)
	{
		if (!_form.TryBuild(out LogSearchRequest? request, out _invalid))
		{
			return;
		}

		if (keepInAddress)
		{
			Navigation.NavigateTo(
				Navigation.GetUriWithQueryParameters(new Dictionary<string, object?>(StringComparer.Ordinal)
				{
					["from"] = _form.From,
					["to"] = _form.To,
					["app"] = request.ApplicationIds is null ? null : string.Join(',', request.ApplicationIds),
					["level"] = request.MinimumLevel,
					["trace"] = request.TraceId,
				}),
				replace: true);
		}

		_entries.Clear();
		_selected = null;
		_cursor = null;
		_answered = false;
		await LoadAsync(request).ConfigureAwait(true);
	}

	// The next page is asked for with the search that was sent, whatever the filters show by now.
	private Task MoreAsync() => _request is null || _busy ? Task.CompletedTask : LoadAsync(_request with { Cursor = _cursor });

	private Task RetryAsync() => _request is null || _busy ? Task.CompletedTask : LoadAsync(_request);

	private async Task LoadAsync(LogSearchRequest request)
	{
		if (_running is not null)
		{
			await _running.CancelAsync().ConfigureAwait(true);
			_running.Dispose();
		}

		CancellationTokenSource run = new();
		_running = run;
		CancellationToken cancellationToken = run.Token;
		_request = request;
		_busy = true;
		_failure = null;
		StateHasChanged();

		ApiResponse<LogPageResponse>? response = null;
		try
		{
			response = await Client.SearchAsync(request, cancellationToken).ConfigureAwait(true);
		}
		catch (Exception exception) when (exception is HttpRequestException or ApiExceptionBase or TimeoutException or OperationCanceledException)
		{
			// Said below, unless a newer search has taken over.
		}

		using (response)
		{
			if (!ReferenceEquals(run, _running))
			{
				return;
			}

			_busy = false;
			if (response is { IsSuccessStatusCode: true, Content: { } page })
			{
				_entries.AddRange(page.Entries);
				_cursor = page.NextCursor;
				_answered = true;
				return;
			}

			Fail(response);
		}
	}

	private void Fail(ApiResponse<LogPageResponse>? response)
	{
		HttpStatusCode? status = response?.StatusCode;
		_failure = status switch
		{
			HttpStatusCode.Unauthorized => ViewStateKind.SignInRequired,
			HttpStatusCode.Forbidden => ViewStateKind.Forbidden,
			_ => ViewStateKind.Error,
		};
		_failureMessage = status switch
		{
			null => "The log API could not be reached.",
			HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => null,
			HttpStatusCode.BadRequest => Detail(response) ?? "The log API refused the search.",
			_ => string.Create(CultureInfo.InvariantCulture, $"The log API answered {(int)status}."),
		};
	}

	// What the API says is wrong with a search.
	private static string? Detail(ApiResponse<LogPageResponse>? response)
	{
		if (response?.Error is ValidationApiException { Content.Detail: { Length: > 0 } detail })
		{
			return detail;
		}

		if (response?.Error is not ApiException { Content: { Length: > 0 } content })
		{
			return null;
		}

		try
		{
			using JsonDocument problem = JsonDocument.Parse(content);

			return problem.RootElement.ValueKind == JsonValueKind.Object && problem.RootElement.TryGetProperty("detail", out JsonElement member)
				? member.GetString()
				: null;
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			return null;
		}
	}

	private LogEntryResponse? _selected;

	private void ShowDetail(LogEntryResponse entry) => _selected = entry;

	private void CloseDetail() => _selected = null;
}
