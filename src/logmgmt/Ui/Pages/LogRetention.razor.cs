// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json;

using Microsoft.AspNetCore.Components;

namespace GoldBull.LogMgmt.Ui.Pages;

/// <summary>Shows the legal holds and the monthly partitions, and places and releases holds.</summary>
public sealed partial class LogRetention : IDisposable
{
	// A change that got no answer may still have been made.
	private const string UNREACHABLE = "The log API could not be reached. Check the list before you try again.";

	private readonly CancellationTokenSource _disposed = new();

	private IReadOnlyList<LogHoldResponse>? _holds;

	private IReadOnlyList<LogPartitionResponse>? _partitions;

	private bool _partitionsForbidden;

	private ViewStateKind? _failure;

	private string? _failureMessage;

	private string _from = string.Empty;

	private string _to = string.Empty;

	private string _application = string.Empty;

	private string _reason = string.Empty;

	private string? _invalid;

	private string? _placed;

	private LogHoldResponse? _releasing;

	private string _releaseReason = string.Empty;

	private bool _busy;

	[Inject]
	private ILogHoldApiClient Client { get; set; } = default!;

	/// <inheritdoc/>
	public void Dispose()
	{
		_disposed.Cancel();
		_disposed.Dispose();
	}

	/// <inheritdoc/>
	protected override async Task OnAfterRenderAsync(bool firstRender)
	{
		// Not while prerendering, which would ask twice.
		if (firstRender)
		{
			await LoadAsync().ConfigureAwait(true);
			StateHasChanged();
		}
	}

	private static bool NeedsIndex(LogPartitionResponse partition)
		=> !partition.Indexed && !partition.Detached && !partition.DetachPending;

	private static string Time(DateTimeOffset time) => time.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

	private static string Month(DateTimeOffset time) => time.UtcDateTime.ToString("yyyy-MM", CultureInfo.InvariantCulture);

	private static string Size(long bytes) => string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024d * 1024d):0.0} MB");

	private async Task LoadAsync()
	{
		CancellationToken cancellationToken = _disposed.Token;
		_failure = null;
		try
		{
			using ApiResponse<IReadOnlyList<LogHoldResponse>> holds = await Client.ListHoldsAsync(cancellationToken: cancellationToken).ConfigureAwait(true);
			if (holds is not { IsSuccessStatusCode: true, Content: { } held })
			{
				Fail(holds.StatusCode);
				return;
			}

			using ApiResponse<IReadOnlyList<LogPartitionResponse>> partitions = await Client.ListPartitionsAsync(cancellationToken).ConfigureAwait(true);
			// A user who reads only some applications works with their holds and gets no partition list.
			_partitionsForbidden = partitions.StatusCode == HttpStatusCode.Forbidden;
			IReadOnlyList<LogPartitionResponse>? months = _partitionsForbidden ? [] : partitions.Content;
			if (months is null || (!_partitionsForbidden && !partitions.IsSuccessStatusCode))
			{
				Fail(partitions.StatusCode);
				return;
			}

			_holds = held;
			_partitions = months;
		}
		catch (Exception exception) when (exception is HttpRequestException or ApiExceptionBase or TimeoutException or OperationCanceledException)
		{
			Fail(null);
		}
	}

	private void Fail(HttpStatusCode? status)
	{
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
			HttpStatusCode.NotFound => "This log API has no retention.",
			_ => string.Create(CultureInfo.InvariantCulture, $"The log API answered {(int)status}."),
		};
	}

	private async Task PlaceAsync()
	{
		_placed = null;
		if (!TryBuild(out LogHoldRequest? request, out _invalid) || _busy)
		{
			return;
		}

		await SendAsync(async cancellationToken =>
		{
			using ApiResponse<LogHoldPlacementResponse> response = await Client.PlaceHoldAsync(request, cancellationToken).ConfigureAwait(true);
			if (response is not { IsSuccessStatusCode: true, Content: { } placement })
			{
				_invalid = response.StatusCode is null ? UNREACHABLE : Detail(response.Error) ?? "The hold could not be placed.";
				return false;
			}

			_placed = Placed(placement);
			_reason = string.Empty;
			return true;
		}).ConfigureAwait(true);
	}

	private bool TryBuild([NotNullWhen(true)] out LogHoldRequest? request, out string? invalid)
	{
		request = null;
		Guid? application = null;
		if (!TryDay(_from, out DateTimeOffset from) || !TryDay(_to, out DateTimeOffset last))
		{
			invalid = "Enter the first and the last day.";
			return false;
		}

		if (last < from)
		{
			invalid = "The last day must not be before the first.";
			return false;
		}

		if (!string.IsNullOrWhiteSpace(_application))
		{
			if (!Guid.TryParse(_application.Trim(), out Guid id))
			{
				invalid = "The application id is not a GUID.";
				return false;
			}

			application = id;
		}

		if (string.IsNullOrWhiteSpace(_reason))
		{
			invalid = "Enter why the data is held.";
			return false;
		}

		// The API holds up to its end, so the last day is held whole.
		request = new LogHoldRequest { ApplicationId = application, From = from, To = last.AddDays(1), Reason = _reason.Trim() };
		invalid = null;
		return true;
	}

	private static bool TryDay(string text, out DateTimeOffset day)
		=> DateTimeOffset.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out day);

	private static string Placed(LogHoldPlacementResponse placement)
	{
		string text = "The hold is placed.";
		if (placement.DroppedMonths.Count > 0)
		{
			text += $" These months were dropped before and are gone: {Months(placement.DroppedMonths)}.";
		}

		if (placement.DetachedMonths.Count > 0)
		{
			text += $" These months are detached and not searchable until the next retention run attaches them: {Months(placement.DetachedMonths)}.";
		}

		return text;
	}

	private static string Months(IEnumerable<DateOnly> months)
		=> string.Join(", ", months.Select(static month => month.ToString("yyyy-MM", CultureInfo.InvariantCulture)));

	private void AskRelease(LogHoldResponse hold)
	{
		_releasing = hold;
		_releaseReason = string.Empty;
		_invalid = null;
		_placed = null;
	}

	private void CancelRelease() => _releasing = null;

	private Task ReleaseAsync()
	{
		if (_releasing is not { } hold || _busy || string.IsNullOrWhiteSpace(_releaseReason))
		{
			return Task.CompletedTask;
		}

		return SendAsync(async cancellationToken =>
		{
			using IApiResponse response = await Client
				.ReleaseHoldAsync(hold.Id, new LogHoldReleaseRequest { Reason = _releaseReason.Trim() }, cancellationToken)
				.ConfigureAwait(true);
			_releasing = null;
			if (!response.IsSuccessStatusCode)
			{
				_invalid = response.StatusCode is null ? UNREACHABLE : Detail(response.Error) ?? "The hold could not be released.";
			}

			// Without an answer the list cannot be read either, and reading it would hide the message.
			return response.StatusCode is not null;
		});
	}

	// One change at a time; the lists are read again when it may have changed them.
	private async Task SendAsync(Func<CancellationToken, Task<bool>> send)
	{
		_busy = true;
		try
		{
			if (await send(_disposed.Token).ConfigureAwait(true))
			{
				await LoadAsync().ConfigureAwait(true);
			}
		}
		catch (Exception exception) when (exception is HttpRequestException or ApiExceptionBase or TimeoutException or OperationCanceledException)
		{
			_invalid = UNREACHABLE;
		}
		finally
		{
			_busy = false;
		}
	}

	// What the API says is wrong with a request.
	private static string? Detail(ApiExceptionBase? error)
	{
		if (error is ValidationApiException { Content.Detail: { Length: > 0 } detail })
		{
			return detail;
		}

		if (error is not ApiException { Content: { Length: > 0 } content })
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
}
