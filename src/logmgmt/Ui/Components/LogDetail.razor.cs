// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;

namespace GoldBull.LogMgmt.Ui.Components;

/// <summary>One log entry with all its fields, and the entries of its trace in the range of the search.</summary>
public sealed partial class LogDetail : IDisposable
{
	private readonly CancellationTokenSource _lifetime = new();

	private readonly List<LogEntryResponse> _trace = [];

	private LogEntryResponse? _opened;

	private LogEntryResponse _shown = default!;

	private string? _traceId;

	private string? _cursor;

	private bool _busy;

	private string? _failure;

	// Counts the traces asked for, so that an answer for an earlier one is dropped.
	private int _generation;

	/// <summary>Gets or sets the entry to show.</summary>
	[Parameter]
	[EditorRequired]
	public LogEntryResponse Entry { get; set; } = default!;

	/// <summary>Gets or sets the start of the range of the search, inclusive.</summary>
	[Parameter]
	[EditorRequired]
	public DateTimeOffset From { get; set; }

	/// <summary>Gets or sets the end of the range of the search, exclusive.</summary>
	[Parameter]
	[EditorRequired]
	public DateTimeOffset To { get; set; }

	/// <summary>Gets or sets what closing does.</summary>
	[Parameter]
	public EventCallback OnClose { get; set; }

	[Inject]
	private ILogSearchApiClient Client { get; set; } = default!;

	/// <inheritdoc/>
	public void Dispose()
	{
		_lifetime.Cancel();
		_lifetime.Dispose();
	}

	/// <inheritdoc/>
	protected override async Task OnParametersSetAsync()
	{
		if (ReferenceEquals(Entry, _opened))
		{
			return;
		}

		_opened = Entry;
		_shown = Entry;
		_traceId = string.IsNullOrEmpty(Entry.TraceId) ? null : Entry.TraceId;
		_trace.Clear();
		_cursor = null;
		_failure = null;
		_busy = false;
		_generation++;
		if (_traceId is not null)
		{
			await LoadAsync().ConfigureAwait(true);
		}
	}

	private static string Format(DateTimeOffset time) => time.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);

	private Task OpenChangedAsync(bool open) => open ? Task.CompletedTask : OnClose.InvokeAsync();

	private async Task LoadAsync()
	{
		if (_busy || _traceId is null)
		{
			return;
		}

		int generation = _generation;
		_busy = true;
		_failure = null;
		ApiResponse<LogPageResponse>? response = null;
		try
		{
			response = await Client.SearchAsync(new LogSearchRequest { From = From, To = To, TraceId = _traceId, Cursor = _cursor }, _lifetime.Token)
				.ConfigureAwait(true);
		}
		catch (Exception exception) when (exception is HttpRequestException or ApiExceptionBase or TimeoutException or OperationCanceledException)
		{
			// Said below, unless another entry was opened.
		}

		using (response)
		{
			if (generation != _generation || _lifetime.IsCancellationRequested)
			{
				return;
			}

			_busy = false;
			if (response is { IsSuccessStatusCode: true, Content: { } page })
			{
				_trace.AddRange(page.Entries);
				_cursor = page.NextCursor;
				return;
			}

			_failure = response?.StatusCode is { } status
				? string.Create(CultureInfo.InvariantCulture, $"The trace could not be read: the log API answered {(int)status}.")
				: "The trace could not be read: the log API could not be reached.";
		}
	}
}
